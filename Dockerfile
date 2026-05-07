FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY TechTask.slnx ./
COPY src/TechTask.Domain/TechTask.Domain.csproj src/TechTask.Domain/
COPY src/TechTask.Application/TechTask.Application.csproj src/TechTask.Application/
COPY src/TechTask.Infrastructure/TechTask.Infrastructure.csproj src/TechTask.Infrastructure/
COPY src/TechTask.Api/TechTask.Api.csproj src/TechTask.Api/
RUN dotnet restore src/TechTask.Api/TechTask.Api.csproj

COPY src/ src/
RUN dotnet publish src/TechTask.Api/TechTask.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

# Run as non-root. The aspnet base image already ships an "app" user (uid 1654 on Debian).
USER app

EXPOSE 8080
ENTRYPOINT ["dotnet", "TechTask.Api.dll"]
