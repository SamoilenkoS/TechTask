using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TechTask.Api.Contracts;
using TechTask.Application.Abstractions;
using TechTask.Application.Models;
using TechTask.Application.Options;

namespace TechTask.Api.Controllers;

[ApiController]
[Route("games")]
public sealed class GamesController(IGameService gameService, IOptions<GameOptions> gameOptions) : ControllerBase
{
    /// <summary>
    /// Create a new game. Returns the game id and initial state. The actual play loop
    /// (advance, cash out) is driven through the SignalR hub.
    /// </summary>
    /// <response code="201">Game created. The response body is the initial <c>StartGameResult</c>.</response>
    /// <response code="400">Validation failure (missing playerId, non-positive bet, invalid risk level, RTP out of range).</response>
    [HttpPost]
    [ProducesResponseType(typeof(StartGameResult), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(string), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateGame([FromBody] CreateGameRequest request, CancellationToken cancellationToken)
    {
        var serviceRequest = StartGameRequest.Create(
            request.PlayerId,
            request.BetAmount,
            request.RiskLevel,
            request.TargetRtp,
            request.Seed,
            request.Lanes,
            gameOptions.Value);

        if (serviceRequest.Validate() is { } error)
        {
            return BadRequest(error);
        }

        var result = await gameService.StartGameAsync(serviceRequest, cancellationToken);
        return CreatedAtAction(nameof(GetGame), new { id = result.GameId }, result);
    }

    /// <summary>Get the current state of a game by id.</summary>
    /// <response code="200">Game found; returns <c>GameStateResult</c>.</response>
    /// <response code="404">No game with that id.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(GameStateResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetGame(Guid id, CancellationToken cancellationToken)
    {
        var state = await gameService.GetGameStateAsync(id, cancellationToken);
        return state is not null ? Ok(state) : NotFound();
    }
}
