using MediatR;
using TechTask.Domain.Abstractions;
using TechTask.Domain.Enums;
using TechTask.Domain.Events;
using TechTask.Domain.Services;

namespace TechTask.Domain.Entities;

public sealed class Game
{
    // Bounded replay-protection cache. Normal games consume ~21 actions; 64 leaves headroom
    // and bounds memory if a client (mis)behaves and floods unique ids.
    private const int ProcessedActionIdsCap = 64;

    private readonly IReadOnlyList<LaneOutcome> _sequence;
    private readonly List<INotification> _domainEvents = [];
    private readonly decimal _betAmount;
    private readonly RiskLevel _riskLevel;
    private readonly decimal _targetRtp;
    private readonly HashSet<string> _processedActionIds = new(StringComparer.Ordinal);
    private readonly Queue<string> _processedActionOrder = new();

    private int _currentStep;
    private GameStatus _status;
    private decimal _currentMultiplier;

    public Guid Id { get; }
    public string PlayerId { get; }
    public long Version { get; private set; }

    public Game(
        Guid id,
        string playerId,
        decimal betAmount,
        RiskLevel riskLevel,
        decimal targetRtp,
        IReadOnlyList<LaneOutcome> sequence)
    {
        if (string.IsNullOrWhiteSpace(playerId))
        {
            throw new ArgumentException("Player ID is required.", nameof(playerId));
        }

        if (betAmount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(betAmount), "Bet must be positive.");
        }

        if (sequence is null || sequence.Count == 0)
        {
            throw new ArgumentException("Sequence cannot be empty.", nameof(sequence));
        }

        OutcomeEngine.ValidateTargetRtp(targetRtp);

        Id = id;
        PlayerId = playerId;
        Version = 0;
        _betAmount = betAmount;
        _riskLevel = riskLevel;
        _targetRtp = targetRtp;
        _sequence = sequence.ToArray();
        _currentStep = 0;
        _currentMultiplier = 1m;
        _status = GameStatus.Active;
        _domainEvents.Add(new GameStartedEvent(Id, PlayerId, _betAmount, _sequence.Count, _riskLevel, _targetRtp));
    }

    /// <summary>
    /// Step onto the next lane. The outcome is fully determined by the pre-generated
    /// sequence — this method only mutates state, computes payout, raises events, and
    /// returns the result to the caller. Behaviour by branch:
    /// <list type="bullet">
    ///   <item>Collision → status becomes <c>GameOver</c>, payout 0, raises <c>GameOverEvent</c>.</item>
    ///   <item>Safe + more lanes ahead → multiplier updates, raises <c>StepAdvancedEvent</c>.</item>
    ///   <item>Safe + last lane → auto-cashout, status becomes <c>CashedOut</c>, raises both
    ///         <c>StepAdvancedEvent</c> and <c>CashedOutEvent</c>.</item>
    /// </list>
    /// </summary>
    public AdvanceResult Advance(IMathService mathService)
    {
        EnsureCanAdvance();

        var outcome = _sequence[_currentStep];
        ++_currentStep;
        ++Version;

        return outcome == LaneOutcome.Collision
            ? RecordCollision()
            : RecordSafeStep(outcome, mathService);
    }

    public CashOutResult CashOut()
    {
        EnsureActive();

        _status = GameStatus.CashedOut;
        var payout = _betAmount * _currentMultiplier;
        ++Version;
        _domainEvents.Add(new CashedOutEvent(Id, _currentStep, _currentMultiplier, payout));
        return new CashOutResult(_currentStep, _currentMultiplier, payout, _status);
    }

    private void EnsureCanAdvance()
    {
        EnsureActive();
        if (_currentStep >= _sequence.Count)
        {
            throw new InvalidOperationException("No more lanes to advance to.");
        }
    }

    private AdvanceResult RecordCollision()
    {
        _status = GameStatus.GameOver;
        _currentMultiplier = 0m;
        _domainEvents.Add(new GameOverEvent(Id, _currentStep));
        return new AdvanceResult(_currentStep, LaneOutcome.Collision, 0m, 0m, _status);
    }

    private AdvanceResult RecordSafeStep(LaneOutcome outcome, IMathService mathService)
    {
        _currentMultiplier = (decimal)mathService.GetMultiplier(_currentStep, _riskLevel, _targetRtp);
        var payout = _betAmount * _currentMultiplier;

        // Stepped onto the final lane safely → auto-cashout so the player isn't left in a
        // state where the only valid next action is CashOut.
        var isEndOfRoad = _currentStep == _sequence.Count;
        if (isEndOfRoad)
        {
            _status = GameStatus.CashedOut;
        }

        _domainEvents.Add(new StepAdvancedEvent(Id, _currentStep, outcome, _currentMultiplier, payout, _status));
        if (isEndOfRoad)
        {
            _domainEvents.Add(new CashedOutEvent(Id, _currentStep, _currentMultiplier, payout));
        }

        return new AdvanceResult(_currentStep, outcome, _currentMultiplier, payout, _status);
    }

    public IReadOnlyList<INotification> DrainDomainEvents()
    {
        var events = _domainEvents.ToList();
        _domainEvents.Clear();
        return events;
    }

    /// <summary>
    /// True when the supplied non-null actionId was already successfully processed.
    /// Callers use this to silently no-op duplicate retries (network hiccup / client retry loop).
    /// </summary>
    public bool IsRetryOf(string actionId) => _processedActionIds.Contains(actionId);

    public void RecordAction(string actionId)
    {
        if (!_processedActionIds.Add(actionId))
        {
            return;
        }

        _processedActionOrder.Enqueue(actionId);
        if (_processedActionOrder.Count > ProcessedActionIdsCap)
        {
            var evicted = _processedActionOrder.Dequeue();
            _processedActionIds.Remove(evicted);
        }
    }

    public void EnsureOwnedBy(string playerId)
    {
        if (!string.Equals(PlayerId, playerId, StringComparison.Ordinal))
        {
            throw new UnauthorizedAccessException("Game does not belong to this player.");
        }
    }

    public GameSnapshot ToSnapshot() =>
        new(Id, PlayerId, Version, _betAmount, _riskLevel, _targetRtp, _sequence.ToArray(), _currentStep, _status, _currentMultiplier, _processedActionOrder.ToArray());

    public static Game Restore(GameSnapshot snapshot)
    {
        var game = new Game(snapshot.Id, snapshot.PlayerId, snapshot.BetAmount, snapshot.RiskLevel, snapshot.TargetRtp, snapshot.Sequence);
        // Discard the GameStartedEvent raised by the constructor — restoration is not a domain event.
        game._domainEvents.Clear();
        game.Version = snapshot.Version;
        game._currentStep = snapshot.CurrentStep;
        game._status = snapshot.Status;
        game._currentMultiplier = snapshot.CurrentMultiplier;
        // Replay action ids through RecordAction so the FIFO cap is enforced consistently
        // even if a corrupted/oversized snapshot is loaded.
        if (snapshot.ProcessedActionIds is not null)
        {
            foreach (var actionId in snapshot.ProcessedActionIds)
            {
                game.RecordAction(actionId);
            }
        }
        return game;
    }

    private void EnsureActive()
    {
        if (_status != GameStatus.Active)
        {
            throw new InvalidOperationException($"Game is not active (current status: {_status}).");
        }
    }
}
