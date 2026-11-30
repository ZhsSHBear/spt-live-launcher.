# Escape From Tushonka — SPT Live Launcher

Лаунчер для **SPT 4.1.x** в стиле live-лаунчера BSG. Контент в игру не добавляет — просто делает запуск удобным:
один ярлык, он сам поднимает сервер, показывает профили и запускает игру.

> ⚠️ Фанатский мод. Не связан с Battlestate Games и командой SPT.
> Для работы нужна **купленная** Escape from Tarkov и установленный SPT.

## Что умеет

- Сам запускает `SPT.Server.exe` в фоне и ждёт, пока он поднимется (если сервер уже запущен — подключается к нему).
- Аккаунт справа сверху, как у BSG: переключение профилей, создание нового, настройки.
- Кнопка «Играть»: логин и запуск игры, лаунчер сворачивается и разворачивается после выхода из игры.
- Проверка лицензионной копии EFT и совпадения версий сервера и клиентского мода SPT.
- Русский и английский язык.
- Свой фон и лого — просто картинки рядом с exe.

## Установка

1. Скачай релиз (или собери сам, см. ниже).
2. Закинь `SPT.LiveLauncher.exe` и `logo.png` в папку, где лежит `SPT.Server.exe`
   (в SPT 4.1 это `SPT_Runtime` внутри папки игры):

   ```
   <папка игры>/
   ├── EscapeFromTarkov.exe
   ├── BepInEx/
   └── SPT_Runtime/
       ├── SPT.Server.exe
       ├── SPT.Launcher.exe
       ├── SPT.LiveLauncher.exe   ← сюда
       └── logo.png               ← сюда
   ```
3. **Один раз** после установки или обновления SPT запусти официальный `SPT.Launcher.exe` —
   он патчит файлы игры. Этот лаунчер патчи не накатывает.
4. Запускай `SPT.LiveLauncher.exe`.

Нужен [.NET 9 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/9.0).

## Свой фон и лого

Положи рядом с `SPT.LiveLauncher.exe`:

- `background.jpg` / `.png` / `.webp` — фон (снизу затемняется под кнопки; лучше 1920×1080 и больше);
- `logo.png` / `.webp` — лого внизу слева (PNG с прозрачностью).

Фона в комплекте нет — подбери свой. Пересобирать ничего не надо, просто перезапусти лаунчер.

## Настройки

Меню аккаунта → «Настройки лаунчера»: язык, адрес сервера, папка игры, сворачивание при запуске,
остановка сервера при выходе. Всё хранится в `SptLiveLauncher.json` рядом с exe:

| Поле | По умолчанию | Что это |
|---|---|---|
| `ServerAddress` | `127.0.0.1:6969` | адрес сервера с портом |
| `ServerExe` | `SPT.Server.exe` | путь к серверу (можно абсолютный) |
| `GamePath` | `null` | папка игры; пусто = папка выше лаунчера |
| `StopServerOnExit` | `true` | гасить сервер при закрытии лаунчера, если его запустил лаунчер |
| `MinimizeOnLaunch` | `true` | сворачиваться при запуске игры |
| `Language` | `null` | `ru` / `en`; пусто = по языку Windows |

Консоль сервера пишется в `SptLiveLauncher-server.log`.

## Сборка

Нужен .NET 9 SDK.

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish
```

Готовые `SPT.LiveLauncher.exe` и `logo.png` будут в `publish/`.

## Как это работает

Лаунчер говорит с сервером так же, как официальный SPT-лаунчер:

- `https://<адрес>/launcher/v2/...`, сертификат самоподписанный;
- тела и ответы — JSON, сжатый zlib. GET: `ping`, `profiles`, `types`, `version`; PUT: `login`, `profile`, `register`;
- игра: `EscapeFromTarkov.exe -force-gfx-jobs native -token=<profileId> -config={'BackendUrl':'https://<адрес>','Version':'live','MatchingVersion':'live'}`.

## Лицензия

Код — [MIT](LICENSE). Делай форки, допиливай, только оставь копирайт.

Лого «Escape From Tushonka» (`assets/logo.png`) принадлежит автору и под MIT не попадает.
Escape from Tarkov и связанные названия, логотипы и арты — собственность Battlestate Games.
