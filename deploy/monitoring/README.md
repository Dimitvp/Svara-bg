# Мониторинг на Svara.bg — ръководство за ползване

Това е практическо ръководство за мониторинг стека (Grafana + Prometheus + Loki + Promtail +
cAdvisor + node-exporter), деплойнат на продукционния сървър. За архитектурните решения (защо
`network_mode: host`, защо отделен compose проект и т.н.) виж коментарите в
[`docker-compose.monitoring.yml`](../../docker-compose.monitoring.yml).

> Реални снимки на екрана от Grafana ще добавим тук след първия деплой и логин — преди това
> инструментите не са пуснати никъде, така че няма какво да се снима. Диаграмите по-долу са
> схематични (Mermaid) и се render-ват автоматично в GitHub/VS Code.

---

## 1. Как е свързано всичко

```mermaid
flowchart TB
    subgraph internet["Интернет"]
        browser["Твоят браузър"]
    end

    subgraph host["Hetzner сървър — 46.62.253.87"]
        nginx["nginx :80/:443\n(публично изложен)"]

        subgraph app["App контейнери (127.0.0.1 само)"]
            identity["identity :5001"]
            game["game :5002"]
            stats["stats :5003"]
            chat["chat :5004"]
        end

        subgraph mon["Monitoring контейнери (127.0.0.1 само, host network)"]
            prom["Prometheus :9090"]
            cadvisor["cAdvisor :8080"]
            nodeexp["node-exporter :9100"]
            loki["Loki :3100"]
            promtail["Promtail"]
            grafana["Grafana :3000"]
        end
    end

    browser -- "HTTPS" --> nginx
    nginx --> identity & game & stats & chat

    prom -- "scrape /metrics" --> identity & game & stats & chat
    prom -- "scrape" --> cadvisor
    prom -- "scrape" --> nodeexp
    promtail -- "чете docker логовете" --> identity & game & stats & chat
    promtail -- "push" --> loki
    grafana -- "query" --> prom
    grafana -- "query" --> loki

    browser -. "SSH тунел (само ти)" .-> grafana
```

**Никой от мониторинг инструментите не е публично достъпен** — само през SSH тунел, точно както
паролите на базите данни не са публични. Това е нарочно решение (виж стъпка 2).

---

## 2. Как да отвориш Grafana

Всичко живее зад SSH — не отваряме нов порт/subdomain за това.

1. На твоя компютър (не на сървъра):
   ```bash
   ssh -L 3000:127.0.0.1:3000 root@46.62.253.87
   ```
   Тази команда остава да "виси" в терминала — това е нормално, тя държи тунела отворен. Не я
   затваряй, докато гледаш Grafana.
2. Отвори в браузъра: **http://localhost:3000**
3. Логин:
   - потребител: `admin`
   - парола: стойността на `GRAFANA_ADMIN_PASSWORD` от `/opt/svara/.env.production` на сървъра
     (виж стъпка 3, ако все още не е генерирана)
4. Като приключиш, `Ctrl+C` в терминала със SSH тунела затваря достъпа.

---

## 3. Еднократна настройка на сървъра (преди първи deploy на стека)

Мониторинг стекът **не** е част от автоматичния CI/CD pipeline (`deploy.yml` пуска само
identity/game/stats/chat/frontend) — вдига се ръчно, веднъж, по същия начин както основния стек:

```bash
# 1. Генерирай парола за Grafana admin (еднократно) и я добави в .env.production на сървъра
ssh root@46.62.253.87 "echo GRAFANA_ADMIN_PASSWORD=\$(openssl rand -base64 24) >> /opt/svara/.env.production"

# 2. Вдигни стека (от /opt/svara на сървъра, след като кодът е вече синхронизиран там)
ssh root@46.62.253.87 '
  cd /opt/svara &&
  docker compose -f docker-compose.monitoring.yml --env-file .env.production up -d
'

# 3. Провери статуса
ssh root@46.62.253.87 'docker ps --filter "name=svara-" --format "table {{.Names}}\t{{.Status}}"'
```

Ако някой контейнер не тръгне — виж раздел 7 "Troubleshooting" по-долу.

---

## 4. "Жив ли е сървърът?" — бърза проверка

**Най-бързият начин** (без изобщо да отваряш Grafana): Prometheus сам следи дали успява да "стигне"
до всяка услуга. В Grafana:

1. Ляво меню → **Explore** (иконата с компас)
2. Избери data source **Prometheus** горе вляво
3. В полето за заявка въведи:
   ```
   up
   ```
4. Резултат `1` = услугата отговаря; `0` = услугата не отговаря (Prometheus не може да я достигне).
   Ще видиш ред за всеки `job` от `deploy/monitoring/prometheus.yml`
   (`svara-identity`, `svara-game`, `svara-stats`, `svara-chat`, `cadvisor`, `node-exporter`).

За автоматичен **alert** (напр. Telegram/email при `up == 0` за повече от 2 минути), Grafana има
вграден Alerting раздел (ляво меню → Alerting → Alert rules) — не е настроен все още, добавя се
отделно, ако потрябва.

---

## 5. Логове — грешки, заявки, кой влиза кога

Всичко минава през **Loki** (ляво меню → Explore → избери data source **Loki**). Езикът за
заявки се казва **LogQL** — прилича на PromQL, но за текст.

### 5.1 Всички логове от една услуга

```
{container="svara-identity"}
```

(смени `svara-identity` с `svara-game` / `svara-stats` / `svara-chat` / `svara-postgres-identity`
и т.н. — това е Docker container name-ът)

### 5.2 Само грешки/предупреждения

Услугите логват структуриран JSON в production (само `Warning+` ниво, за да не се трупат
разходи) — можеш да филтрираш по ниво:

```
{container="svara-game"} | json | level=~"Error|Fatal"
```

### 5.3 Кой е влизал — audit trail за login/logout

Логин/logout събитията са специален случай — логват се **винаги** на ниво Information (дори в
production), с email и IP адрес, независимо от общия `Warning+` праг. Категорията им е `Audit`:

```
{container="svara-identity"} | json | Properties_SourceContext="Audit" | line_format "{{.RenderedMessage}}"
```

> `SourceContext` (без `Properties_` представка) **не работи** — Loki-ният `| json` парсър
> сплесква вложения Serilog `Properties` обект с `_` представка, така че полето реално се казва
> `Properties_SourceContext`. Заявка с голото име не гърми, просто тихо не връща нищо — лесно се
> пропуска. `RenderedMessage` е добавено полето с вече заместени плейсхолдъри (`{Email}`, `{Ip}`)
> — без `line_format` ще видиш суровия `MessageTemplate` с буквални `{Email}`/`{Ip}` в текста,
> а истинските стойности само в `Properties_Email`/`Properties_Ip`.

Ще видиш редове от вида:
```
Login succeeded dimitar@example.com from 46.62.253.87
Login failed dimitar@example.com from 46.62.253.87
Login locked out dimitar@example.com from 46.62.253.87
Logout dimitar
```

Искаш само неуспешни опити (напр. да провериш за brute-force опити)?

```
{container="svara-identity"} | json | Properties_SourceContext="Audit" |= "failed" | line_format "{{.RenderedMessage}}"
```

### 5.4 Комбиниране — грешки от всички услуги наведнъж

```
{container=~"svara-(identity|game|stats|chat)"} | json | level=~"Error|Fatal"
```

---

## 6. Метрики и дашборди

Datasource-ите (Prometheus + Loki) са вече автоматично конфигурирани при първо пускане на
Grafana (виж `grafana/provisioning/datasources/datasources.yml`) — не трябва да ги добавяш
ръчно.

### 6.1 Свои дашборди — provision-нати автоматично от git, без ръчна настройка

Три дашборда живеят в `grafana/provisioning/dashboards/json/` и се зареждат сами при всяко
стартиране на Grafana (папка **Svara.bg** в лявото меню → Dashboards) — не се import-ват ръчно,
редактират се като код и след redeploy на мониторинг стека новата версия е там автоматично.
Всичките три по подразбиране показват **последните 24 часа** и имат филтър "Услуга" горе
(identity/game/stats/chat), ако искаш да стесниш само до една:

| Дашборд | Показва |
|---|---|
| **Грешки (Errors)** | Общ брой грешки за 24ч, тренд по услуга, и суров лог на всяка грешка/fatal — замества `{container=...} \| json \| level=~"Error\|Fatal"` заявката, която иначе трябва да пишеш всеки път. |
| **Системни логове (Info)** | Audit trail за вход/изход (кой, кога, от кой IP), брой неуспешни опити за вход, брой предупреждения, плюс останалите системни Information/Warning логове (изчистени от HTTP/Hub шума — той е в дашборда по-долу). |
| **Активност на потребителите** | "Кой какво прави" (само хора, без ботовете) — брой уникални потребители, топ 10 най-хитвани REST ендпойнти, топ 10 най-активни потребители, суров лог на всеки REST hit (метод, path, статус, кой потребител, IP, времетраене) и суров лог на всяко SignalR hub действие (JoinTable, PlaceBet и т.н. — там минава основната геймплей активност). |
| **Играчи: от гост до регистрация** | Фунията на играча: започнали като гост → седнали → изиграли поне 1 ръка → над 5 ръце → регистрирани, плюс сядания на празна маса и ръце по маса. Отговаря на "играе ли някой и къде го губим". |
| **Ботове и задържане** | Дали хората стоят по-дълго, когато на масата има ботове: всяка сесия на човек на маса (от сядане до ставане) от Game (`Seat session ended`), групирана по това кой е седял там при сядането (`bots` / `people` / `mixed` / `alone`) — брой сесии, средно минути, средно изиграни ръце, колко хора са се върнали за втора сесия, сесии на час, и логът кога ботовете правят място и се връщат. |

Всеки REST заявка и всяко hub действие вече носи `UserId` (OAuth `sub` claim, или `anonymous`
ако няма логнат потребител) и `Ip` в структурираните полета на лог реда — точно затова тези
дашборди могат да показват "кой го е хитнал и кога" без допълнителен ръчен logging код във всеки
endpoint.

Ако искаш да редактираш дашборд през Grafana UI (пробваш нова заявка и т.н.) — промените се
пазят в базата на Grafana, но **изчезват при следващ `docker compose up` с нов образ**, ако не ги
прехвърлиш обратно в JSON файла в git. За постоянна промяна: редактирай `.json` файла в
`grafana/provisioning/dashboards/json/`, качи го на сървъра (виж "Как да качиш промяна" по-долу)
и рестартирай Grafana контейнера.

### 6.2 Готови community дашборди за метрики (Prometheus) — добавят се веднъж, ръчно

За CPU/RAM/диск на сървъра и request rate/latency по услуга по-удобно е да ползваш готови,
поддържани от общността дашборди (твърде обемисти, за да си заслужава да ги пазим в git):

1. Ляво меню → **Dashboards** → **New** → **Import**
2. Въведи ID и избери Prometheus като data source:

   | Дашборд | ID | Показва |
   |---|---|---|
   | Node Exporter Full | `1860` | CPU, RAM, диск, мрежа на самия сървър |
   | Docker Container & Host Metrics (cAdvisor) | `19908` | Ресурси по контейнер (кой яде най-много RAM/CPU) |
   | ASP.NET Core | `19924` | Request rate, latency, грешки по .NET услуга |

3. **Save**.

### 6.3 Как да качиш промяна в дашбордите/конфига на сървъра

`deploy/monitoring/**` **не** е част от автоматичния CI/CD (`deploy.yml` следи само `src/**`) —
качва се ръчно:

```bash
scp -r deploy/monitoring root@46.62.253.87:/opt/svara/deploy/
ssh root@46.62.253.87 'cd /opt/svara && docker compose -f docker-compose.monitoring.yml --env-file .env.production up -d --force-recreate grafana promtail'
```

---

## 8. Email alerting (Grafana → `system@svara.bg`)

Grafana вече е конфигуриран (`docker-compose.monitoring.yml`) да изпраща поща през Brevo SMTP
relay, но е неактивен, докато не се добавят credentials. Еднократна настройка:

1. Регистрирай безплатен акаунт в Brevo (`brevo.com`) и добави `svara.bg` като sending domain
   (Settings → Senders & Domains) — Brevo дава SPF/DKIM TXT записи за добавяне в Hetzner DNS
   Console (отделен track от Proton верификацията, не се застъпват).
2. Вземи SMTP credentials: Settings → SMTP & API → SMTP.
3. Добави в `/opt/svara/.env.production` на сървъра и вдигни Grafana наново:

   ```bash
   ssh root@46.62.253.87 "cat >> /opt/svara/.env.production" <<'EOF'
   BREVO_SMTP_LOGIN=<login от Brevo>
   BREVO_SMTP_KEY=<SMTP key от Brevo>
   EOF
   ssh root@46.62.253.87 'cd /opt/svara && docker compose -f docker-compose.monitoring.yml --env-file .env.production up -d --force-recreate grafana'
   ```

4. В Grafana UI → **Alerting → Contact points** → нов Email contact point с адрес
   `system@svara.bg` (изисква вече верифициран Proton домейн и създаден адрес — виж стъпка 3 в
   основния email setup).
5. **Alerting → Notification policies** → default policy → избери новия contact point.
6. **Alerting → Alert rules** → добави правило (напр. `up == 0` за 2 минути, или Loki заявка за
   `level=~"Error|Fatal"`), обвързано с contact point-а от стъпка 4.

---

## 7. Troubleshooting

**Контейнер не тръгва:**
```bash
ssh root@46.62.253.87 'docker logs svara-grafana --tail 50'
# смени с svara-prometheus / svara-loki / svara-promtail / svara-cadvisor / svara-node-exporter
```

**Grafana пита за парола, а не помниш стойността:**
```bash
ssh root@46.62.253.87 'grep GRAFANA_ADMIN_PASSWORD /opt/svara/.env.production'
```

**Prometheus target-и показват "DOWN" в Status → Targets:** обикновено значи услугата още не е
рестартирана след добавянето на `/metrics` endpoint-а — провери с `docker ps` дали
identity/game/stats/chat са actually пресъздадени след последния deploy, не просто "Up" от преди.

**SSH тунелът "увисва" или прекъсва:** сървърът търпи постоянен интернет brute-force шум по SSH
(документирано в deployment бележките) — просто отвори нов тунел, нормално е.

**Искаш да спреш целия monitoring стек временно** (напр. да освободиш RAM):
```bash
ssh root@46.62.253.87 'cd /opt/svara && docker compose -f docker-compose.monitoring.yml down'
```
Основното приложение (`docker-compose.prod.yml`) не се засяга — това е отделен compose проект.
