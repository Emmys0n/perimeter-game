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
