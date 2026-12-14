# Blazor browser smoke tests

The four tests in `smoke.test.js` exercise startup, navigation, synthetic member
validation and correction, and the actual checker ZIP download. The ZIP test
checks the CTR and the integrity and presence of the review workbook.

## Prerequisites and setup

Install .NET 8 SDK, Node.js 18 or later, and Python 3 (available as `python`).
From the repository root in Windows PowerShell:

```powershell
dotnet build .\dotnet\TenderTool.Web\TenderTool.Web.csproj -c Release
Push-Location .\dotnet\TenderTool.BrowserTests
npm ci
npx playwright install chromium
npm test
Pop-Location
```

Run `npm test` again to repeat the suite. Rebuild the web project after changing
application code. `npm ci` uses the committed lockfile; Chromium is installed
in the normal Playwright browser cache, not the repository.

## Isolation and troubleshooting

Each test launches its own FastAPI and Release Blazor servers on
operating-system-assigned loopback ports, with a separate temporary
application-data directory and autosave and reference databases. Browser
contexts and member data are synthetic. The application reads the repository's
normal reference files. The fixture does not connect to an existing server
and filters inherited application configuration. It stops only the servers it
started and removes its temporary directory after both servers exit.

Tests fail on browser errors and report bounded server output on failure. If
startup fails, check the Release build and the reported server output. If
Chromium is missing, rerun the browser installation command above. If cleanup
fails, the error reports the temporary directory and owned server PID; inspect
them before manual cleanup. Do not stop unrelated servers. A missing `python`
command prevents ZIP verification.

Add independent `test` cases to `smoke.test.js` using `isolatedTest`, accessible
selectors, synthetic input and event-based waits. Do not use real member data,
credentials, shared databases or fixed ports. These smoke tests do not replace
the .NET and Python regression suites or broader browser coverage.
