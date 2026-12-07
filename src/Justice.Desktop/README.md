# Justice для Windows

Для сборки и запуска нужен .NET 10 SDK на Windows. Из корня репозитория запустите клиент командой:

```powershell
dotnet run --project src/Justice.Desktop
```

По умолчанию клиент подключается к `https://localhost:7146`. Для другого сервера задайте `JUSTICE_SERVER_URL` или передайте адрес аргументом:

```powershell
dotnet run --project src/Justice.Desktop -- --server https://localhost:7146
```

Клиент использует доверие Windows к сертификату HTTPS. Для локального сертификата разработчика на своей машине можно выполнить `dotnet dev-certs https --trust`. Для общего сервера используйте сертификат, доверенный на рабочих компьютерах.

Сборка комплекта файлов для установки на Windows x64:

```powershell
dotnet publish src/Justice.Desktop -c Release -r win-x64 --self-contained false -o artifacts/desktop
```

На клиентском компьютере требуется .NET Desktop Runtime 10. Установка — распаковка всего каталога в папку приложения. Запуск — `Justice.Desktop.exe`. Для удаления закройте приложение и удалите папку установки. При обновлении замените весь комплект файлов. Сеанс хранится только в памяти приложения, данные задач и рабочего времени сохраняет сервер.
