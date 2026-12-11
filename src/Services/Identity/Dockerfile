FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files first for restore layer caching
COPY src/Shared/Svara.Shared.csproj                                src/Shared/
COPY src/Shared/Infrastructure/Svara.Shared.Infrastructure.csproj  src/Shared/Infrastructure/
COPY src/Services/Identity/Svara.Identity.csproj                   src/Services/Identity/
RUN dotnet restore src/Services/Identity/Svara.Identity.csproj

COPY src/Shared/            src/Shared/
COPY src/Services/Identity/ src/Services/Identity/

RUN dotnet publish src/Services/Identity/Svara.Identity.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
# curl is used by the Docker/compose HEALTHCHECK to hit /health.
# tzdata is required for TimeZoneInfo.FindSystemTimeZoneById("Europe/Sofia") — the daily
# streak bonus's day boundary — neither is present in the base image.
RUN apt-get update && apt-get install -y --no-install-recommends curl tzdata \
    && rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish .
EXPOSE 8080
ENTRYPOINT ["dotnet", "Svara.Identity.dll"]
