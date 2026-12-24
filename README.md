# Свара.bg

Онлайн игра на свара (сварка), българската игра на карти с три карти: маси за 2 до 9 играчи, залагания на тъмно и на светло, свара при равенство. На живо на [svara.bg](https://svara.bg).

## Структура
| Проект | Отговорност |
|---|---|
| `src/Shared` | Общ домейн: карти, тесте, ръка, точкуване на комбинациите, договорите на събитията |
| `src/Services/Identity` | Регистрация и вход (OpenIddict, OAuth2 + JWT), профили, гости, чипове |
| `src/Services/Game` | Маси, места, рундове, залагания, раздаване; SignalR хъб за играта в реално време |
| `src/Services/Stats` | История на рундовете, статистика на играчите, класации |
| `src/Services/Chat` | Общ чат и чат на масата |
| `src/Services/Bots` | Ботовете на официалните маси и на няколко маси, които създават сами: играят през същия хъб като човек и виждат само своите карти |
| `src/Services/Admin` | Администрация (само през SSH тунел) |
| `src/Frontend` | Angular SPA: лоби, маса, класации, живият квартал на фона |
| `src/Frontend.Admin` | Angular приложение за администрацията |
| `tests/*` | xUnit тестове за всяка услуга, Playwright E2E за фронтенда, бенчмаркове |

.NET 10, ASP.NET Core, SignalR, Angular 21, PostgreSQL (по една база на услуга), Redis, RabbitMQ, Docker.

## Стартиране на компютъра
```
cp .env.example .env        # и попълни стойностите
docker compose up -d --build
```
Сайтът е на http://localhost:4200. Подробно, включително пускане на услугите една по една, в [RUNNING_LOCALLY.md](RUNNING_LOCALLY.md).

## Тестове
```
dotnet test Svara.slnx
cd src/Frontend && npx ng test --watch=false
```
E2E тестовете искат целия стек в Docker: вж. [tests/Frontend.E2E/README.md](tests/Frontend.E2E/README.md).
