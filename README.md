# PgDataViewer (Web API + Sencha ExtJS)

Funktional identisch zur Razor-Pages-Version: ein einziger Benutzeraccount,
rein lesender Zugriff auf eine PostgreSQL-Tabelle, beliebig viele
unabhängige "Fenster" mit Autorefresh, änderbarer Zeilenanzahl und
UND-verknüpfter Filterung je Spalte. Architektonisch aber ein anderer
Aufbau: das Backend ist eine reine JSON-Web-API (.NET 8, ASP.NET Core), das
Frontend eine Single-Page-App mit **Sencha ExtJS** (Classic Toolkit). Die
"Fenster" sind hier `Ext.window.Window`-Instanzen innerhalb einer einzigen
Browser-Seite (Desktop-/MDI-Stil), nicht mehr echte Browser-Tabs.

## Wichtiger Hinweis zu diesem Projekt

Sencha ExtJS ist eine **kommerzielle, lizenzpflichtige** Bibliothek – das
SDK selbst ist hier **nicht** enthalten und muss von dir eingebunden werden
(siehe unten). Der komplette ExtJS-Anwendungscode (`wwwroot/app/**`) wurde
sorgfältig nach der ExtJS-Classic-API geschrieben, konnte in dieser
Umgebung aber **nicht gegen ein echtes SDK ausgeführt/getestet werden** –
anders als das restliche Backend, das vollständig gebaut und end-to-end
getestet wurde (Login, Session, `/api/schema`, `/api/data`, Ausliefern der
statischen Dateien – alles verifiziert). Test es also einmal gründlich,
bevor du dich darauf verlässt; kleinere Anpassungen (siehe
"Bekannte Unsicherheiten" unten) können je nach genauer ExtJS-Version nötig
sein.

## 1. ExtJS-SDK einbinden

Diese App nutzt bewusst **keinen Sencha Cmd Build** (kein `app.json`,
kein `sencha app build`), sondern lädt ExtJS klassisch per `<script>`-Tag –
das funktioniert mit jedem SDK ohne zusätzliches Tooling. Aus deinem
SDK-Download (bzw. dem `build`-Ordner deiner Lizenz) brauchst du:

```
wwwroot/ext/ext-all.js                                  <- Production-Build
wwwroot/ext/classic/theme-triton/resources/theme-triton-all.css   <- Theme-CSS
```

Kopiere dazu den Inhalt des `build`-Ordners deines SDKs komplett nach
`wwwroot/ext/` (also z. B. `ext-6.x.x/build/*` → `wwwroot/ext/*`). Falls
deine Lizenz ein anderes Standard-Theme mitbringt als "triton" (z. B.
"crisp", "classic", "material"), passe den Pfad in `wwwroot/index.html`
entsprechend an. Für die Entwicklung kannst du in `index.html` testweise
`ext-all-debug.js` statt `ext-all.js` referenzieren (bessere
Fehlermeldungen und Stacktraces im Browser).

Der `ext/`-Ordner ist im Projekt nur als leeres Platzhalter-Verzeichnis
angelegt – ohne die SDK-Dateien bleibt die Seite nach dem Login leer bzw.
die Browser-Konsole zeigt 404-Fehler für `ext/ext-all.js`.

## 2. Konfiguration

Identisch zur Razor-Version, nur ein anderer Default-Port (8081 statt
8080, damit beide Varianten bei Bedarf parallel laufen können):

```jsonc
{
  "Kestrel": { "Endpoints": { "Http": { "Url": "http://0.0.0.0:8081" } } },
  "ConnectionStrings": { "Postgres": "Host=localhost;Port=5432;Database=mydb;Username=readonly_user;Password=CHANGE_ME;SSL Mode=Prefer" },
  "TableName": "log_messages",
  "DefaultPageSize": 200,
  "LoadMoreStep": 200,
  "MaxRowLimit": 5000,
  "DefaultRefreshSeconds": 5,
  "AppAuth": { "Username": "admin", "PasswordHash": "" }
}
```

Passwort-Hash erzeugen (gleicher Mechanismus wie in der Razor-Version):

```bash
dotnet run -- hash-password "MeinSicheresPasswort"
# nach dem Publish:
dotnet PgDataViewer.Api.dll hash-password "MeinSicheresPasswort"
```

Read-only Datenbank-Rolle: siehe Razor-Version, identisch.

## 3. Bauen & Starten

```bash
dotnet restore
dotnet run
```

Standard-URL: `http://localhost:8081`. Veröffentlichung für Linux
(framework-dependent, plattformunabhängig):

```bash
dotnet publish -c Release -o out
cd out
dotnet PgDataViewer.Api.dll
```

Denk daran, vor dem Kopieren nach `out/` bzw. auf den Server dein
ExtJS-SDK in `wwwroot/ext/` einzufügen (siehe oben) – `dotnet publish`
kopiert den kompletten `wwwroot`-Ordner inklusive `ext/` automatisch mit,
sofern die Dateien zu diesem Zeitpunkt schon dort liegen.

Reverse-Proxy (Apache/nginx) davor: funktioniert nach demselben Prinzip
wie in der Razor-Version (`X-Forwarded-Proto`/`X-Forwarded-Prefix`,
`ForwardedHeaders.XForwardedPrefix` ist bereits in `Program.cs` aktiviert).
Der Unterschied hier: alle Pfade in `login.html`/`index.html`/`app.js` sind
bewusst **relativ** (kein führendes „/“) statt über `Url.Content`/`Url.Page`
serverseitig aufgelöst – dadurch funktioniert die App unter einem
Unterpfad wie `/logs/` bereits automatisch, ganz ohne die
`X-Forwarded-Prefix`-Klimmzüge der Razor-Version. Die Kestrel-Konfiguration
selbst (Port, `X-Forwarded-Proto` fürs HTTPS-Cookie) bleibt trotzdem
relevant und funktioniert identisch.

## 4. Architektur / Unterschiede zur Razor-Version

- **Backend**: reine JSON-API statt serverseitig gerenderter Seiten.
  `Models/` und `Services/` (Spaltenschema, Passwort-Hashing,
  Datenbankzugriff) sind praktisch unverändert aus der Razor-Version
  übernommen – exakt dieselbe Filterlogik (UND-Verknüpfung, Zahlen mit
  Operatoren, Zeitstempel-Bereiche), dasselbe Query-Parameter-Schema.
  - `POST /api/auth/login` – `{username, password}` als JSON-Body
  - `POST /api/auth/logout`
  - `GET /api/auth/session` – 401, falls nicht angemeldet
  - `GET /api/schema` – Spaltenliste (Name/Label/Typ) + UI-Konfiguration
    (Seitengröße, Lade-Schritt, Obergrenze, Autorefresh-Intervall)
  - `GET /api/data` – wie bisher, `limit` + je Spalte ein Filterparameter
    (`spaltenname`, bei Zeitstempeln `spaltenname_from`/`_to`)
- **Frontend**: `wwwroot/login.html` (framework-freie, eigenständige
  Login-Seite) plus `wwwroot/index.html` + `wwwroot/app/*.js` (die
  ExtJS-SPA). Die SPA lädt beim Start einmalig `/api/auth/session` (leitet
  bei 401 zu `login.html` um) und `/api/schema`, baut daraus dynamisch
  Grid-Spalten, Filterformular und Store-Felder – Spalten
  hinzufügen/entfernen/umsortieren funktioniert weiterhin **ausschließlich**
  über `Models/TableSchema.cs`, ohne jeden Frontend-Code anzufassen.
- **"Fenster"**: `PgDataViewer.view.TableWindow` (`Ext.window.Window`),
  erzeugt über den "+ Neues Fenster öffnen"-Button im Viewport bzw. den
  gleichnamigen Button in jedem Fenster selbst. Beliebig viele gleichzeitig
  offen, jedes mit eigenem Autorefresh-Timer, eigenem Filterzustand und
  eigener Zeilenanzahl (nicht in der URL gespeichert wie bei den
  Browser-Tabs der Razor-Version, sondern einfach so lange erhalten, wie
  das Fenster offen ist).
- **Sicherheitsmodell (bewusste Vereinfachung)**: Kein CSRF-Token-Schema
  wie in der Razor-Version (dort durch Razor Pages' Antiforgery
  automatisch vorhanden). Begründung: `/api/data` und `/api/schema` sind
  reine Lesezugriffe ohne Zustandsänderung; `/api/auth/login` als
  CSRF-Ziel würde einem Angreifer nichts nützen (er kennt das Passwort
  nicht); `/api/auth/logout` per CSRF auszulösen wäre bestenfalls lästig.
  Das Auth-Cookie ist zusätzlich `SameSite=Strict` gesetzt, was
  Cross-Site-Requests mit Cookie ohnehin in praktisch allen modernen
  Browsern unterbindet. Für ein internes Monitoring-Tool mit einem
  einzigen Benutzeraccount ist das ein angemessener, bewusst einfacher
  Ansatz – nicht "vergessen", sondern eine Abwägung, die in einem
  öffentlicheren/mehrbenutzerfähigen Kontext anders ausfallen müsste.

## 5. Bekannte Unsicherheiten (weil ungetestet)

Da hier keine lizenzierte ExtJS-Instanz zum Ausprobieren zur Verfügung
stand, bitte beim ersten Start besonders auf Folgendes achten:

- **Theme-Pfad**: `wwwroot/index.html` referenziert
  `ext/classic/theme-triton/resources/theme-triton-all.css` – falls dein
  SDK dieses Theme nicht enthält, zeigt die Seite nur unformatiertes HTML.
  Passe den Pfad auf das Theme an, das dein SDK/Paket mitbringt.
- **ExtJS-Version**: Die verwendeten APIs (`Ext.window.Window`,
  `Ext.grid.Panel`, `Ext.form.field.*`, `Ext.data.Store`, `Ext.Ajax`,
  `Ext.Object.each`, `Ext.Date.format`) sind seit ExtJS 5/6 stabil und
  sollten mit jeder 6.x/7.x-Classic-Version funktionieren; bei sehr alten
  (4.x) oder Modern-Toolkit-Lizenzen können Anpassungen nötig sein.
- **Zeitstempel-Filter**: bewusst als zwei einfache Textfelder
  ("von"/"bis", Format wie `2026-08-01 00:00:00`) statt eines
  ExtJS-Datum/Zeit-Pickers umgesetzt – robuster/einfacher zu verifizieren
  ohne Testmöglichkeit. Ein hübscherer Date-/Time-Picker lässt sich bei
  Bedarf nachrüsten (`Ext.form.field.Date` + eigenes Zeit-Feld).
- **Bitte nach dem ersten Start die Browser-Konsole prüfen** – bei
  fehlenden Dateien (SDK nicht kopiert) oder API-Fehlern erscheint dort
  sofort eine aussagekräftige Meldung.

## Projektstruktur

```
PgDataViewer.Api/
├── Program.cs                     Web-API, Auth, Endpunkte, Static-File-Hosting
├── Models/                        TableSchema, ColumnDefinition, ColumnType, AppOptions
├── Services/                      DataQueryService, PasswordHasher
└── wwwroot/
    ├── login.html                 Framework-freie Login-Seite
    ├── index.html                 ExtJS-App-Shell (lädt SDK + app.js)
    ├── ext/                       <- HIER dein ExtJS-SDK (build/*) einfügen
    └── app/
        ├── app.css
        ├── app.js                 Bootstrap: Session-Check, Schema laden, Viewport erzeugen
        └── view/
            ├── Viewport.js        Kopfzeile, "+ Neues Fenster öffnen"
            └── TableWindow.js     Ein "Fenster": Grid, Filter, Autorefresh, Zeilenanzahl
```
