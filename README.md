<h1 align="center">Zapret UI</h1>

<p align="center">
  Русскоязычный интерфейс для <a href="https://github.com/Flowseal/zapret-discord-youtube">Flowseal / zapret-discord-youtube</a> на Windows
</p>

<p align="center">
  <strong><a href="https://github.com/Mengrell/Zapret-UI/releases/latest/download/ZapretUI.exe">Скачать для Windows 10 и 11 x64</a></strong>
  · <a href="https://github.com/Mengrell/Zapret-UI/releases/latest">Последний релиз</a>
</p>

Zapret UI помогает проверить стратегии в вашей сети, выбрать подходящую по пингу и управлять службой из одного окна. Это независимая оболочка. Стратегии, скрипты и сетевые компоненты входят в сборку Flowseal.

<p align="center"><img src="docs/overview.gif" width="840" alt="При подключении сфера превращается в волну, а при отключении снова собирается в сферу"></p>

## Первый запуск

1. Скачайте `ZapretUI.exe` в папку с правом записи. Запустите файл и подтвердите запрос прав администратора. Для интерфейса нужен Microsoft Edge WebView2 Runtime.
2. В **Обзоре** нажмите **Проверка стратегий**, выберите **HTTP и пинг** и нажмите **Начать тест**. Перед проверкой отключите Zapret и закройте стратегии, запущенные вручную.
3. Откройте **Выбранная стратегия**. В начале списка появятся до пяти лучших результатов с пингом. Выберите стратегию, нажмите **Подключить** и подтвердите установку службы.

> Закрытие окна не останавливает Zapret. Служба запускается вместе с Windows. Чтобы остановить и удалить её, нажмите **Отключиться**.

Настройки, списки и последние 25 отчётов хранятся в `%APPDATA%\ZapretDesktop`. Открыть каталог можно кнопкой **Локальная папка**.

## Обновления

В разделе **Обновления** приложение и компоненты Flowseal обновляются отдельно. Нажмите **Проверить** в нужном блоке, затем **Обновить**, если доступна новая версия.

Если старая версия запрашивает GitHub CLI, закройте приложение и замените EXE файлом из [последнего релиза](https://github.com/Mengrell/Zapret-UI/releases/latest). Вход в GitHub не требуется.

<details>
<summary>Windows 7 SP1 x64 · экспериментальная сборка</summary>

[Скачать ZapretUI-Win7.exe](https://github.com/Mengrell/Zapret-UI/releases/latest/download/ZapretUI-Win7.exe). Нужен WebView2 Runtime версии 109.0.1518.46 или новее в ветке 109. Запуск на Windows 7 не проверен. Используемые версии .NET 6 и WebView2 больше не получают обновления безопасности.

</details>

## Компоненты и лицензии

[Flowseal](https://github.com/Flowseal/zapret-discord-youtube) · [zapret2](https://github.com/bol-van/zapret2) · [WinDivert](https://github.com/basil00/WinDivert)

[Лицензия Flowseal](Flowseal-LICENSE.txt) · [Уведомления .NET и WebView2](ThirdPartyNotices.txt)
