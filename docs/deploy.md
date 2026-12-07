# Деплой Периметра

## Сборка релиза

В рабочей копии без незакоммиченных изменений выполните `bash scripts/package-release.sh`. Нужны Unity **6000.5.8f1** с модулем **Web Build Support** и **.NET 10 SDK**. Для установки Unity вне стандартного пути macOS задайте `UNITY_EDITOR`.

Архив `Build/Releases/perimeter-<хеш-коммита>.tar.gz` содержит один комплект Unity WebGL и ASP.NET Core. Для повторной установки того же коммита используйте уже собранный архив.

## Первичная настройка Linux с systemd

На сервере нужен ASP.NET Core Runtime **10.0**. Для чистой установки создайте системного пользователя `perimeter` и установите следующий юнит как `/etc/systemd/system/perimeter.service`. Если игра уже развернута, перед переходом на этот юнит проверьте действующие маршруты и службу, сделайте согласованную резервную копию SQLite и перенесите её в указанный каталог данных с правами пользователя `perimeter`.

```ini
[Unit]
Description=Perimeter game
After=network.target

[Service]
User=perimeter
StateDirectory=perimeter
WorkingDirectory=/srv/perimeter/current/server
ExecStart=/usr/bin/dotnet /srv/perimeter/current/server/Perimeter.Server.dll
Environment=ASPNETCORE_URLS=http://127.0.0.1:5080
Environment=ReleaseRoot=/srv/perimeter
Environment=Accounts__DatabasePath=/var/lib/perimeter/perimeter.sqlite
Environment=UseLoopbackProxy=true
NoNewPrivileges=true
ProtectSystem=strict
ProtectHome=true
PrivateTmp=true
CapabilityBoundingSet=
Restart=on-failure
RestartSec=2

[Install]
WantedBy=multi-user.target
```

Для внешнего доступа направьте HTTPS-прокси на `127.0.0.1:5080`. Например, в HTTPS-блоке Nginx добавьте следующий маршрут. Он сохраняет публичный адрес для проверки запросов и пропускает WebSocket.

```nginx
location / {
    proxy_pass http://127.0.0.1:5080;
    proxy_http_version 1.1;
    proxy_set_header Host $http_host;
    proxy_set_header X-Forwarded-Proto $scheme;
    proxy_set_header X-Forwarded-For $remote_addr;
    proxy_set_header Upgrade $http_upgrade;
    proxy_set_header Connection $perimeter_connection;
}
```

Переменную `$perimeter_connection` задайте в блоке `http`.

```nginx
map $http_upgrade $perimeter_connection {
    default upgrade;
    '' close;
}
```

После проверки конфигурации прокси выполните `sudo systemctl daemon-reload`. Включить автозапуск можно командой `sudo systemctl enable perimeter.service` после успешной первой выкладки.

## Выкладка и откат

После согласования скопируйте на сервер архив из доверенной сборки и `scripts/deploy-release.sh`. Выполните `sudo bash deploy-release.sh install perimeter-<хеш-коммита>.tar.gz`. Скрипт установит релиз, переключит активную версию и перезапустит службу. Он проверит `/health`, `/version`, главную страницу и загрузчик Unity. Если перезапуск или проверка завершится ошибкой, скрипт вернёт предыдущую версию. При первой неудачной установке он остановит службу.

Для ручного отката выполните `sudo bash deploy-release.sh activate <хеш-предыдущего-коммита>`. База SQLite хранится отдельно от релизов. Старые файлы Unity остаются доступны открытым вкладкам по их версионным адресам.

После выкладки проверьте через публичный HTTPS-адрес открытие игры, вход или восстановление сессии, список онлайна и кнопку **Проверить связь** в `/?prototype=1`. При наличии открытой вкладки с предыдущей версией проверьте появление кнопки **Обновить игру**.

## GitHub Actions

[Perimeter release](../.github/workflows/perimeter-release.yml) запускается при каждом пуше в `release`. Для повторного запуска вручную выберите ту же ветку. Джоба `package` собирает архив Unity WebGL и ASP.NET Core, а `deploy` передаёт архив серверу через SSH.

### Настройка Mac для Codex

1. Откройте существующий проект в Codex на Mac и проверьте `git remote -v`. GitHub Actions сам скачает коммит из `release` в отдельную чистую рабочую копию. Сохраняйте локальные изменения проекта обычными коммитами.
2. Установите .NET 10 SDK и Unity **6000.5.8f1** с модулем **Web Build Support**. Войдите в Unity Hub под тем же пользователем macOS, который будет запускать runner, и проверьте активную лицензию.
3. Проверьте SDK и редактор в терминале этого пользователя:

   ```bash
   uname -m
   command -v dotnet
   dotnet --list-sdks
   unity_editor=/Applications/Unity/Hub/Editor/6000.5.8f1/Unity.app/Contents/MacOS/Unity
   test -x "$unity_editor" && "$unity_editor" -version
   test -d "$(dirname "$unity_editor")/PlaybackEngines/WebGLSupport" ||
     test -d "$(dirname "$unity_editor")/../PlaybackEngines/WebGLSupport"
   ```

4. В [Settings → Actions → Runners](https://github.com/Emmys0n/perimeter-game/settings/actions/runners) выберите **New self-hosted runner → macOS**. Для `arm64` выберите **ARM64**, для `x86_64` — **x64**. Выполните команды скачивания и проверки архива, показанные GitHub, в каталоге вне проекта, например `$HOME/actions-runner-perimeter`.
5. К команде регистрации `./config.sh` со свежим токеном из GitHub добавьте `--name perimeter-mac --labels unity-webgl`. Введите её в терминале на Mac. Затем в том же каталоге выполните `./run.sh` и оставьте терминал открытым для первого прогона. В списке GitHub runner появится с метками `self-hosted`, `macOS` и `unity-webgl`.

   После первого прогона можно остановить `./run.sh` и запустить runner через пользовательскую службу macOS. Выполните команды от того же пользователя:

   ```bash
   ./svc.sh install
   ./svc.sh start
   ./svc.sh status
   ```

При установке Unity через Hub используется стандартный путь `/Applications/Unity/Hub/Editor/6000.5.8f1/Unity.app/Contents/MacOS/Unity`. Для другого пути задайте переменную репозитория `PERIMETER_UNITY_EDITOR` в **Settings → Secrets and variables → Actions → Variables**. Проверьте, что `dotnet` доступен в `PATH` процесса runner.

### Настройки и проверка выкладки

В **Settings → Environments → production** разрешите выкладку из `release`. Для выкладки сразу после сборки оставьте обязательное ручное подтверждение выключенным. Добавьте переменные окружения:

- `PERIMETER_SSH_HOST` — `84.21.166.182`.
- `PERIMETER_SSH_PORT` — `2222`.
- `PERIMETER_SSH_USER` — `tox1c`.

Добавьте два секрета окружения:

- `PERIMETER_SSH_KEY` — приватный ключ отдельной пары для GitHub Actions в формате OpenSSH, без парольной фразы. Публичный ключ установите на сервере с ограничением команды, показанным ниже.
- `PERIMETER_SSH_KNOWN_HOSTS` — проверенная строка ключа сервера вида `[84.21.166.182]:2222 ssh-ed25519 AAAA…`. Сверьте отпечаток ключа с отпечатком из доверенной консоли сервера.

После подключения runner проверьте [Perimeter release](https://github.com/Emmys0n/perimeter-game/actions/workflows/perimeter-release.yml). Если запуска в очереди нет, выберите **Run workflow → release**. В успешной сборке появится артефакт `perimeter-<хеш-коммита>`. Затем должна завершиться джоба **Deploy to production**. На сервере выполните:

```bash
systemctl is-active perimeter.service
curl -fsS http://127.0.0.1:5080/health
curl -fsS http://127.0.0.1:5080/version
```

Версия должна совпадать с SHA коммита запуска GitHub Actions. Если сборка остаётся в очереди, проверьте, что Mac включён и runner с меткой `unity-webgl` доступен. Если сборка проходит, а выкладка завершается ошибкой, откройте лог **Deploy to production**.

### Серверный приёмник для systemd

После согласования установите [приёмник](../scripts/receive-release.sh) и [установщик](../scripts/deploy-release.sh) как файлы администратора в `/usr/local/libexec/perimeter/`. В `authorized_keys` пользователя `tox1c` запись ключа runner должна иметь следующий вид. Вместо `<публичный-ключ>` подставляется целая строка публичного ключа.

```text
restrict,command="/bin/bash /usr/local/libexec/perimeter/receive-release.sh" <публичный-ключ>
```

Для пользователя выкладки создайте приватный каталог `/var/lib/perimeter-deploy/inbox` с правами `0700` и дайте ему запись в каталог релизов `/srv/perimeter`. Службе `perimeter.service` нужны чтение релизов и запись в её собственный каталог SQLite. Пользователю выкладки нужны только права перезапуска и остановки именно `perimeter.service`, например через ограниченное правило Polkit. Установщик запускается от пользователя выкладки. Архивы и распакованные релизы учитывайте в квоте диска, если на узле работают другие сервисы.

Джоба передаёт архив через stdin команды `perimeter-release <хеш-коммита> <sha256-архива>`. Приёмник обрабатывает один релиз за раз, ограничивает приём 10 минутами и 1 ГиБ, сверяет SHA-256 и вызывает `deploy-release.sh install`. Установщик активирует релиз и проверяет его доступность. Временный архив удаляется после завершения.
