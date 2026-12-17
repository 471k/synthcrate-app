# syntax=docker/dockerfile:1

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY ["SynthCrate.API/SynthCrate.API.csproj", "SynthCrate.API/"]
COPY ["SynthCrate.Application/SynthCrate.Application.csproj", "SynthCrate.Application/"]
COPY ["SynthCrate.Infrastructure/SynthCrate.Infrastructure.csproj", "SynthCrate.Infrastructure/"]
COPY ["SynthCrate.Contracts/SynthCrate.Contracts.csproj", "SynthCrate.Contracts/"]
COPY ["SynthCrate.Domain/SynthCrate.Domain.csproj", "SynthCrate.Domain/"]
RUN dotnet restore "SynthCrate.API/SynthCrate.API.csproj"

COPY SynthCrate.API/ SynthCrate.API/
COPY SynthCrate.Application/ SynthCrate.Application/
COPY SynthCrate.Infrastructure/ SynthCrate.Infrastructure/
COPY SynthCrate.Contracts/ SynthCrate.Contracts/
COPY SynthCrate.Domain/ SynthCrate.Domain/

RUN dotnet publish "SynthCrate.API/SynthCrate.API.csproj" \
    -c Release \
    -o /app/publish \
    --no-restore \
    /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

RUN apt-get update \
    && apt-get install -y --no-install-recommends curl ffmpeg \
    && rm -rf /var/lib/apt/lists/* \
    && groupadd -r appuser && useradd -r -g appuser appuser
COPY --from=build /app/publish .
USER appuser

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

HEALTHCHECK --interval=30s --timeout=5s --start-period=15s --retries=3 \
    CMD ["curl", "-f", "http://localhost:8080/health/live"]

ENTRYPOINT ["dotnet", "SynthCrate.API.dll"]
