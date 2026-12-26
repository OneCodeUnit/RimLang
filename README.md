# RimLang

Инструменты для работы с локализацией RimWorld.

## Сборка и тесты

Из корня репозитория на Windows, macOS или Linux с установленным SDK .NET 11 выполните:

```sh
dotnet restore RimLang.slnx
dotnet build RimLang.slnx --configuration Release --no-restore
dotnet test RimLang.slnx --configuration Release --no-build
```

Для браузерных тестов Chromium, Firefox и WebKit установите PowerShell 7 и запустите:

```sh
dotnet build tests/RimLang.Browser.Tests/RimLang.Browser.Tests.csproj --configuration Release
pwsh tests/RimLang.Browser.Tests/bin/Release/net11.0/playwright.ps1 install --only-shell chromium firefox webkit
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=chromium
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=firefox
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=webkit
```

На Linux добавьте к команде установки браузеров `--with-deps`. По умолчанию Playwright запускает Chromium.

На macOS в графическом сеансе разрешите автоматизацию Safari командой `safaridriver --enable`. После сборки браузерных тестов выполните отдельную проверку через Selenium и системный SafariDriver.

```sh
dotnet test tests/RimLang.Browser.Tests -c Release --no-build -e RIMLANG_BROWSER=safari --filter FullyQualifiedName~SafariBrowserTests
```

Safari доступен для локальной проверки. CI проверяет решение на трёх ОС, затем на Windows проверяет запуск пакета и выполняет тесты интерфейса в Chromium, Firefox и WebKit. Артефакт `RimLang-win-x64` хранится 14 дней.

## Запуск

```sh
dotnet run --project src/RimLang.Web
```

[Windows-поставка, запуск и VS Code](docs/local-host.md) · [Перенос настроек из WinForms](docs/settings.md) · [Перевод игры](docs/game-update.md) · [SDK внешних операций](docs/plugins.md)
