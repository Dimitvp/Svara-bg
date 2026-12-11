FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy project files first for restore layer caching
COPY src/Shared/Svara.Shared.csproj                                src/Shared/
COPY src/Shared/Infrastructure/Svara.Shared.Infrastructure.csproj  src/Shared/Infrastructure/
COPY src/Services/Bots/Svara.Bots.csproj                           src/Services/Bots/
RUN dotnet restore src/Services/Bots/Svara.Bots.csproj

COPY src/Shared/        src/Shared/
COPY src/Services/Bots/ src/Services/Bots/

RUN dotnet publish src/Services/Bots/Svara.Bots.csproj \
    -c Release -o /app/publish --no-restore

# A worker, not a web app: no HTTP port, no health endpoint. Still the aspnet image: the shared
# logging (Svara.Shared.Infrastructure, via Serilog.AspNetCore) needs the ASP.NET Core framework.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "Svara.Bots.dll"]
