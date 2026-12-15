# Terrain Agent Toolkit

Пакет для работы с Unity Terrain через Unity CLI. В редакторе можно создавать и редактировать рельеф, моделировать эрозию, наносить текстуры, размещать растительность и проверять результат. Созданные ландшафты остаются стандартными объектами Unity Terrain.

![Демосцена Amber Pass в Unity URP](Documentation~/AmberPass.png)

## Установка

1. В Unity откройте **Window → Package Management → Package Manager**.
2. Нажмите **+ → Install package from git URL**.
3. Вставьте адрес и нажмите **Install**:

   ```text
   https://github.com/AndreiUsoltsev/unitymoduleterrainagenttoolkit.git
   ```

**Проверенная конфигурация:** Unity 6000.7.0f1, Unity Pipeline 1.1.0, Unity CLI 1.3.0.

## Демосцена Amber Pass

Чтобы посмотреть сцену со скриншота, откройте проект с URP. В **Package Manager → Terrain Agent Toolkit → Samples** нажмите **Import** рядом с **Amber Pass**. Откройте `AmberPass.unity` в `Assets/Samples`.

## Быстрый старт через Unity CLI

Откройте проект в Unity и запустите PowerShell 7.3+ в корне проекта. Проверьте подключение к редактору, список команд и доступные ландшафты:

```powershell
unity status
unity command terrain --help
unity command terrain list --format json
```

Для первого запуска сохраните [Highlands.json](Examples/Highlands.json) в корне проекта. Этот пример создаёт горный рельеф с эрозией без дополнительных ассетов.

```powershell
$plan = Get-Content ./Highlands.json -Raw | ConvertFrom-Json
unity command terrain create --format json --config ($plan | ConvertTo-Json -Depth 20 -Compress)
```

По умолчанию включён предпросмотр: сцена не изменится. Откройте файл по пути из `images[0]`, чтобы увидеть карту влажности рельефа.

Чтобы создать Terrain, выполните `$plan.preview = $false`, повторите команду `unity command terrain create` с теми же параметрами и сохраните сцену.

## Работа с существующим Terrain

Для команды `terrain batch` укажите в `target` строковый `id` из `terrain list` или уникальное имя объекта. Перед применением изменений сделайте резервную копию и проверьте результат с `preview: true`.

- [ImproveExisting.json](Examples/ImproveExisting.json) — сглаживание рельефа, осыпание грунта и привязка деревьев к поверхности. Задайте центр и радиус области в `region`.
- [Woodland.json](Examples/Woodland.json) — покраска и размещение растительности. Сначала назначьте слои и прототипы, затем сверьте их индексы через `terrain get_prototypes`.

[Справочник команд, параметров и примеров](SKILL.md)
