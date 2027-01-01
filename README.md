<p align="center">
  <img src="docs/readme/banner.svg" width="100%" alt="Zapret UI — подбор стратегий и управление Zapret">
</p>

<p align="center">
  <a href="https://github.com/Mengrell/Zapret-UI/releases/latest/download/ZapretUI.exe"><img src="docs/readme/windows.svg" width="288" alt="Скачать Zapret UI для Windows 10 и 11 x64"></a>
  &nbsp;
  <a href="https://github.com/Mengrell/Zapret-UI/releases/latest/download/ZapretUI-Win7.exe"><img src="docs/readme/windows7.svg" width="288" alt="Скачать экспериментальную сборку для Windows 7 SP1 x64"></a>
</p>

<p align="center">
  <a href="https://github.com/Mengrell/Zapret-UI/releases/latest"><img src="https://img.shields.io/github/v/release/Mengrell/Zapret-UI?style=flat-square&amp;label=%D0%A1%D1%82%D0%B0%D0%B1%D0%B8%D0%BB%D1%8C%D0%BD%D0%B0%D1%8F%20%D0%B2%D0%B5%D1%80%D1%81%D0%B8%D1%8F&amp;labelColor=1b2530&amp;color=64edc4" alt="Последняя стабильная версия"></a>
  <a href="https://github.com/Mengrell/Zapret-UI/releases"><img src="https://img.shields.io/github/downloads/Mengrell/Zapret-UI/total?style=flat-square&amp;label=%D0%A1%D0%BA%D0%B0%D1%87%D0%B8%D0%B2%D0%B0%D0%BD%D0%B8%D0%B9&amp;labelColor=1b2530&amp;color=9fd6ff" alt="Всего скачиваний файлов во всех релизах"></a>
</p>

**Zapret UI** — независимый интерфейс для [Flowseal / zapret-discord-youtube](https://github.com/Flowseal/zapret-discord-youtube) на Windows. Проверьте доступность сайтов, сравните пинг и запустите подходящую стратегию из одного окна. Стратегии, скрипты и сетевые компоненты поставляет Flowseal.

<p align="center"><img src="docs/overview.gif" width="840" alt="Выбор стратегии и подключение в Zapret UI. Сфера превращается в волну и обратно"></p>

## Первый запуск

1. Скачайте EXE для своей версии Windows в папку с правом записи. Запустите файл и подтвердите запрос прав администратора. Для интерфейса нужен Microsoft Edge WebView2 Runtime.
2. Отключите Zapret и закройте стратегии, запущенные вручную. В **Обзоре** откройте **Проверка стратегий → HTTP и пинг** и нажмите **Начать тест**.
3. Откройте **Выбранная стратегия**. В начале списка появятся до пяти лучших результатов с пингом. Выберите стратегию, нажмите **Подключить** и подтвердите установку службы.

> Закрытие окна оставляет службу включённой. Она запускается вместе с Windows. Чтобы остановить и удалить её, нажмите **Отключиться**.

<details>
<summary>Windows 7 SP1 x64 · экспериментальная сборка</summary>

Для `ZapretUI-Win7.exe` нужен WebView2 Runtime версии 109.0.1518.46 или новее в ветке 109. Запуск на Windows 7 не проверен. Используемые версии .NET 6 и WebView2 больше не получают обновления безопасности.

</details>

## Обновления и данные

В разделе **Обновления** можно обновить Zapret UI и сборку Flowseal по отдельности. Нажмите **Проверить** в нужном блоке, затем **Обновить**. Если старая версия запрашивает GitHub CLI, закройте приложение и замените EXE файлом из [последнего стабильного релиза](https://github.com/Mengrell/Zapret-UI/releases/latest).

Кнопка **Локальная папка** открывает `%APPDATA%\ZapretDesktop`. Здесь хранятся настройки, списки и последние 25 отчётов.

## Разработка и лицензии

[Структура проекта, сборка и тестирование](docs/architecture.md) · [История версий](https://github.com/Mengrell/Zapret-UI/releases)

[Flowseal](https://github.com/Flowseal/zapret-discord-youtube) · [zapret2](https://github.com/bol-van/zapret2) · [WinDivert](https://github.com/basil00/WinDivert) · [Лицензия Flowseal](Flowseal-LICENSE.txt) · [Уведомления .NET и WebView2](ThirdPartyNotices.txt)
