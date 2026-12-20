# RimLang

Инструменты для работы с локализацией RimWorld.

## Сборка и тесты

Из корня репозитория на Windows, macOS или Linux с установленным SDK .NET 11 выполните:

```sh
dotnet restore RimLang.slnx
dotnet build RimLang.slnx --configuration Release --no-restore
dotnet test RimLang.slnx --configuration Release --no-build
```

Для Chromium E2E установите PowerShell 7 и запустите:

```sh
dotnet build tests/RimLang.Browser.Tests/RimLang.Browser.Tests.csproj --configuration Release
pwsh tests/RimLang.Browser.Tests/bin/Release/net11.0/playwright.ps1 install --only-shell chromium
dotnet test tests/RimLang.Browser.Tests/RimLang.Browser.Tests.csproj --configuration Release --no-build
```

На Linux при установке Chromium добавьте `--with-deps`, чтобы установить системные зависимости. CI выполняет эти проверки для Windows, macOS и Ubuntu. После успеха всех прогонов он собирает автономный артефакт `RimLang-win-x64`.

## Запуск

```sh
dotnet run --project src/RimLang.Web
```

[Windows-поставка, запуск и VS Code](docs/local-host.md) · [Перенос настроек из WinForms](docs/settings.md) · [Перевод игры](docs/game-update.md) · [SDK внешних операций](docs/plugins.md) · [План миграции](docs/migration-plan.md)
