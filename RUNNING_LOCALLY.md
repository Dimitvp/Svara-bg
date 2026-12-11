# Running Svara.bg Locally

## Prerequisites

- Docker Desktop (for infrastructure)
- .NET 10 SDK
- Node.js 22+ and npm

---

## Step 1 — Start infrastructure

```powershell
docker-compose up -d postgres-identity postgres-game postgres-stats redis rabbitmq
```

Wait ~10 seconds for healthchecks to pass. Verify with:

```powershell
docker-compose ps
```

All five services should show `healthy`.

---

## Step 2 — Start backend services

Open **three separate terminals** in the repo root:

**Terminal 1 — Identity (port 5001)**
```powershell
dotnet run --project src/Services/Identity --launch-profile http
```

**Terminal 2 — Game (port 5002)**
```powershell
dotnet run --project src/Services/Game --launch-profile http
```

**Terminal 3 — Stats (port 5003)**
```powershell
dotnet run --project src/Services/Stats --launch-profile http
```

Each service auto-applies its database migrations on first startup.

---

## Step 3 — Start the frontend (port 4200)

**Terminal 4**
```powershell
cd src/Frontend
npm install        # first time only
npm start
```

Open `http://localhost:4200` in your browser.

---

## Port map

| Service | Local URL |
|---|---|
| Angular SPA | http://localhost:4200 |
| Identity | http://localhost:5001 |
| Game | http://localhost:5002 |
| Stats | http://localhost:5003 |
| RabbitMQ UI | http://localhost:15672 (user: svara, pass: SvaraRabbit123!) |

---

## Infrastructure passwords (local only)

These are in `.env` and `appsettings.Development.json`:

| Secret | Value |
|---|---|
| Postgres password | `SvaraLocal123!` |
| Redis password | `SvaraRedis123!` |
| RabbitMQ password | `SvaraRabbit123!` |

> **Security:** These passwords are for local Docker containers only. Never reuse them in production.
> Production/Staging configuration must live in `appsettings.Production.json` or environment
> variables — both are gitignored and must never be committed.
> Use `appsettings.Development.local.json` (also gitignored) to override any value locally
> without touching the committed file.

---

## Inspecting the databases

### Option 1 — psql in the container (no tools needed)

```powershell
# Identity DB
docker exec -it svara-postgres-identity psql -U svara -d svara_identity

# Game DB
docker exec -it svara-postgres-game psql -U svara -d svara_game

# Stats DB
docker exec -it svara-postgres-stats psql -U svara -d svara_stats
```

Useful psql commands once inside:

```sql
\dt                  -- list all tables
\d "AspNetUsers"     -- describe a table
SELECT * FROM "AspNetUsers";
SELECT * FROM "OpenIddictApplications";
\q                   -- exit
```

### Option 2 — one-liner query from PowerShell

```powershell
docker exec svara-postgres-identity psql -U svara -d svara_identity -c 'SELECT "Id","UserName","Email" FROM "AspNetUsers";'
```

### Option 3 — GUI client (pgAdmin, DBeaver, TablePlus, VS Code PostgreSQL extension)

Connect with these settings:

| Setting | Identity | Game | Stats |
| --- | --- | --- | --- |
| Host | `localhost` | `localhost` | `localhost` |
| Port | `5432` | `5433` | `5434` |
| User | `svara` | `svara` | `svara` |
| Password | `SvaraLocal123!` | `SvaraLocal123!` | `SvaraLocal123!` |
| Database | `svara_identity` | `svara_game` | `svara_stats` |

---

## Stopping everything

```powershell
docker-compose down
```

Add `-v` to also delete all database volumes (fresh start):

```powershell
docker-compose down -v
```
