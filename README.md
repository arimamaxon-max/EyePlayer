<div align="center">

<img src="assets/eyeplayer-icon.png" width="112" alt="EyePlayer" />

# EyePlayer

**Стильный музыкальный плеер для Windows и Android**  
YouTube + SoundCloud в одной библиотеке · 3D ASCII-глаз под бас · автосинхронизация избранного

<br/>

[![Скачать для Windows](https://img.shields.io/badge/Скачать_для_Windows-EyePlayer--Win.zip_(74.3_МБ)-0EA5E9?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/arimamaxon-max/EyePlayer/releases/latest/download/EyePlayer-Win.zip)
&nbsp;
[![Скачать для Android](https://img.shields.io/badge/Скачать_для_Android-EyePlayer--Android.apk_(22.0_МБ)-34D399?style=for-the-badge&logo=android&logoColor=white)](https://github.com/arimamaxon-max/EyePlayer/releases/latest/download/EyePlayer-Android.apk)

<sub>[Все версии и список изменений →](https://github.com/arimamaxon-max/EyePlayer/releases/latest)</sub>

</div>

---

## Скриншоты

<p align="center">
  <img src="assets/eyeplayer-pc-mixes.jpg" width="100%" alt="EyePlayer для Windows — джемы и 3D ASCII-глаз на фоне зимнего леса" />
  <br/>
  <sub><b>Windows:</b> прозрачное стекло 80% поверх анимированного зимнего леса, живой 3D ASCII-глаз и вкладка «Джемы»</sub>
</p>

<p align="center">
  <img src="assets/eyeplayer-pc-queue.jpg" width="100%" alt="EyePlayer для Windows — очередь с обложками и waveform-плеером" />
  <br/>
  <sub><b>Windows:</b> очередь с мини-обложками, бейджами YT/SC, эквалайзером и капсульным плеером с waveform-перемоткой</sub>
</p>

---

## Что это такое?

**EyePlayer** — быстрый и минималистичный аудиоплеер с единым поиском и медиатекой **YouTube + SoundCloud**, фирменным живым **3D ASCII-глазом**, который реагирует на бас, и адаптивной темой **Chameleon** под цвет обложки трека.

Работает напрямую на устройстве — **без браузера и лишнего мусора**, только чистый звук (на ПК через `mpv`, на Android через нативный `ExoPlayer`).

---

## Установка за 1 минуту

### 💻 Windows
1. Нажми **«Скачать для Windows»** выше (`EyePlayer-Win.zip`).
2. **Распакуй архив целиком** в любую удобную папку (важно: папка `bin/` должна лежать рядом с `EyePlayer.exe` — в ней движки `mpv.exe` и `yt-dlp.exe`).
3. Запусти **`EyePlayer.exe`**.

> Если Windows SmartScreen покажет предупреждение о неизвестном издателе — нажми **«Подробнее» → «Выполнить в любом случае»** (файл не подписан дорогим сертификатом).

### 📱 Android
1. Нажми **«Скачать для Android»** прямо с телефона (`EyePlayer-Android.apk`).
2. Открой скачанный `.apk` (если телефон попросит — разреши установку из этого браузера / файлового менеджера).
3. Установи и запускай **EyePlayer**.

---

## Как подключить аккаунт YouTube (по желанию)

Без входа работают поиск, публичные плейлисты и треки SoundCloud.  
Если войти в **один и тот же Google / YouTube аккаунт** на ПК и на телефоне (**Настройки ⚙ → «Войти в YouTube»**):

- Откроются твои личные **джемы** и **плейлисты YouTube**.
- Вкладка **«Избранное»** автоматически синхронизируется между ПК и Android через отдельный **приватный** плейлист **`EyePlayer Favorites`** (туда попадают **только** треки, которым ты поставил ★ внутри EyePlayer — без случайных роликов из обычных лайков YouTube).

---

## Основные фишки

- **Единый плеер YouTube + SoundCloud** — поиск, ссылки на треки/плейлисты, авто-подбор альтернативы с другого источника, если один не ответил.
- **Мгновенный старт** — на ПК работает `VISIONOS 0.1` с предпроверкой ссылок и живым fallback на `yt-dlp`; на Android `OkHttpStreamDataSource` с общим `ConnectionPool`, приоритетом `Opus/WebM` и прогревом ссылок следующих треков.
- **Живой 3D ASCII-глаз** — реагирует на бас и взгляд курсора (на ПК), режим **«Только глаз»** + **полный экран на ПК** (`F11` / кнопка в углу / двойной клик по шапке).
- **Оформление** — темы `Obsidian`, `Frost`, `Crimson`, `Chameleon` (цвет под обложку), прозрачное стекло поверх анимированного зимнего леса, waveform-перемотка, синхронные тексты песен (**LRCLIB**).
- **Звук** — пресеты (`Bass`, `Slowed`, `Nightcore`), скорость, 5-полосный эквалайзер, Auto-EQ, кроссфейд, таймер сна, повтор трека или плейлиста.
- **Офлайн и мобильный кэш** — на Android следующие треки автоматически предзагружаются в локальный кэш (можно очистить в Настройках), чтобы музыка не обрывалась при плохом интернете.
- **Wi-Fi перенос** — синхронизация медиатеки с ПК на телефон в локальной сети (**Настройки → «Wi-Fi → Телефон»**).

---

## Структура репозитория и сборка из исходников

```text
windows/   — исходники ПК-версии (C# WinForms, .NET Framework 4)
android/   — исходники Android-версии (Kotlin, Jetpack Compose, Media3 ExoPlayer)
assets/    — иконка и скриншоты EyePlayer
```

### Windows
```powershell
cd windows
.\setup_deps.ps1   # скачивает mpv.exe и yt-dlp.exe в bin/
.\build.ps1        # собирает EyePlayer.exe
```

### Android
Открой папку `android/` в Android Studio (JDK 17) или собери через Gradle:
```bash
cd android
gradle assembleDebug
```

---

## Частые вопросы

<details>
<summary><b>Трек на SoundCloud долго грузится или сразу переключается?</b></summary>
В некоторых сетях без VPN доступ к аудиосерверам SoundCloud ограничивается провайдером. Плеер автоматически ждёт несколько секунд и сам ищет этот же трек на YouTube.
</details>

<details>
<summary><b>Есть ли в репозитории или архиве личные данные / cookies?</b></summary>
Нет. Вся папка <code>data/</code>, cookies, токены и <code>local.properties</code> исключены через <code>.gitignore</code>. Вход в аккаунт хранится строго локально на твоём устройстве.
</details>

<details>
<summary><b>Windows удаляет или блокирует файл при запуске?</b></summary>
Добавь папку с <code>EyePlayer.exe</code> в исключения антивируса и убедись, что архив полностью распакован, а не запускается прямо из окна WinRAR/Проводника.
</details>

---

<div align="center">
<sub>Собрано для удобного прослушивания музыки на ПК и Android · <a href="https://github.com/arimamaxon-max/EyePlayer/releases/latest">Скачать последнюю версию</a></sub>
</div>