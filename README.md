# Terrain Agent Toolkit

Редакторный UPM-пакет Interactive Software для работы со стандартным Unity Terrain через группу `terrain` в Unity CLI. Код и тесты компилируются только для Editor. Сгенерированные TerrainData, слои и растительность остаются штатными ресурсами Unity.

![Долина Amber Pass в Unity URP](Documentation~/AmberPass.png)

## Установка

Для установки из закрытого репозитория настройте доступ Git к GitHub. В Unity откройте Package Manager → Install package from git URL и введите `https://github.com/AndreiUsoltsev/unitymoduleterrainagenttoolkit.git`.

В проекте Packages исходники уже лежат в `Assets/unitymoduleterrainagenttoolkit`. Для этого варианта в проекте нужны `com.unity.pipeline` 1.1.0, Newtonsoft JSON 3.2.2, URP 17 и стандартные модули Terrain, Terrain Physics и Image Conversion. Зависимости перечислены в `package.json`.

В другом проекте Unity 6 откройте Package Manager → Install package from disk и выберите `package.json` отдельной копии модуля за пределами Assets. Для архива .tgz используйте Install package from tarball. Оставляйте в проекте только одну копию. Проверенная конфигурация — Unity 6000.7.0f1, Pipeline 1.1.0 и Unity CLI 1.3.0.

## Демо Amber Pass

В проекте с URP откройте Package Manager → Terrain Agent Toolkit → Samples → Amber Pass → Import. Откройте `AmberPass.unity` из импортированной папки в `Assets/Samples`. Если в проекте уже есть `Assets/AmberPass/AmberPass.unity`, откройте её напрямую. Повторный импорт создаст дубликаты с теми же GUID.

На участке 512 × 512 м две тропы проходят через хвойный лес и альпийские луга у озера. Рельеф, покраска и рассадка выполнены с помощью команд модуля. Дальние вершины, домик, ограждения, небо и вода созданы отдельно для этой сцены. Отражение гор в озере запечено. Для смены ракурса отключите основную камеру и включите одну из камер в группе `Viewpoints`.

## Быстрый старт

Откройте проект в Unity и запустите PowerShell 7.3+ из корня проекта. Эти команды покажут каталог инструментов, доступные ландшафты и создадут PNG острова на временных данных.

```powershell
unity command terrain --help
unity command terrain list --format json
$plan = '{"name":"Island","width":512,"length":512,"height":80,"preview":true,"operations":[{"op":"generate","seed":12345,"scale":115,"island":true}]}'
unity command terrain create --format json --config $plan
```

Откройте путь из `images[0]`. Для создания объекта повторите команду с `preview:false`. Появится новый объект и отдельный ассет `Assets/TerrainData*.asset`. Сохранение сцены остаётся за пользователем. Уровень воды используется как числовой порог. Команда из этого примера не добавляет поверхность воды, текстуры и префабы.

## Правка существующего Terrain

Открой сцену с обычным Unity Terrain. Модуль работает и с ландшафтами, сделанными вручную или другими генераторами. Сначала узнай ID и мировые границы объекта.

```powershell
unity command terrain list --format json
$edit = Get-Content 'Assets/unitymoduleterrainagenttoolkit/Examples/ImproveExisting.json' -Raw | ConvertFrom-Json
$edit.target = 'Terrain'
unity command terrain info --format json --config (@{target=$edit.target} | ConvertTo-Json -Compress)
```

[ImproveExisting.json](Examples/ImproveExisting.json) по умолчанию делает предпросмотр сглаживания, трёх проходов осыпания и привязки имеющихся деревьев к поверхности. Новые слои, деревья и трава не добавляются. Подставь уникальное имя или строковый ID из list вместо Terrain. Выбери центр внутри границ area и радиус в мировых единицах. Для установки через UPM укажи путь к копии примера.

```powershell
foreach ($step in $edit.operations) {
    $step.region.x = 120
    $step.region.z = 85
    $step.region.radius = 20
}
$edit.preview = $true
unity command terrain batch --format json --config ($edit | ConvertTo-Json -Compress -Depth 20)
```

Открой PNG из `images[0]`. Для применения установи `$edit.preview = $false` и повтори последнюю команду. Все три шага отменяются вместе через Unity Undo. Проверь результат и сохрани TerrainData через `unity command terrain save --format json --config (@{target=$edit.target} | ConvertTo-Json -Compress)`. До применения проверь общие ссылки на TerrainData и наличие резервной копии. При отсутствии region шаг действует на весь ландшафт.

## Ландшафт с эрозией и биомами

В модуле доступна 51 команда. В комплект входят три JSON-примера. [Highlands.json](Examples/Highlands.json) работает без внешних ассетов. На участке 512 × 512 м он объединяет крупные формы, изогнутые гребни и мелкий шум, моделирует перенос грунта водой, осыпание и выводит карту влажности.

```powershell
$examples = 'Assets/unitymoduleterrainagenttoolkit/Examples'
$plan = Get-Content "$examples/Highlands.json" -Raw | ConvertFrom-Json
unity command terrain create --format json --config ($plan | ConvertTo-Json -Compress -Depth 20)
```

При установке из UPM укажи фактическую папку Examples в кэше пакета или используй отдельные файлы JSON. Для создания Terrain установи `$plan.preview = $false` и повтори команду. После этого проверь индексы через `get_prototypes` и назначь ресурсы.

[Woodland.json](Examples/Woodland.json) — пример для уже созданного Highlands. Он предполагает четыре слоя (почва, скала, осыпь, мох), два прототипа Terrain Trees (скала и дерево) и три Terrain Details (куст, папоротник, трава) именно в этом порядке. Исправь индексы под свой набор. Обе конфигурации по умолчанию запускаются в режиме предпросмотра.

```powershell
$biome = Get-Content "$examples/Woodland.json" -Raw | ConvertFrom-Json
unity command terrain batch --format json --config ($biome | ConvertTo-Json -Compress -Depth 20)
```

Материал `set_material` подключается отдельно и поддерживает до четырёх Terrain Layers. Трёхосевая проекция и микровысота работают в шейдере URP. В сборку попадает шейдер назначенного материала. Все алгоритмы генерации выполняются в редакторе.

Полный справочник, примеры покраски и расстановки растительности, правила отмены и проверки изображений находятся в [SKILL.md](SKILL.md).

## Проверка

```powershell
unity recompile
unity command test run --mode editor --filter-type assembly --filter TerrainAgentToolkit.Tests --format json
unity command console status --format json
```

В проекте-потребителе для запуска тестов UPM добавьте `com.interactivesoftware.terrainagenttoolkit` в `testables` файла Packages/manifest.json. Тесты создают временные объекты, снимки и ассеты, затем удаляют их. Камеры требуют графического устройства.

## Структура

- `Editor/TerrainCommandRegistry.cs` принимает JSON, возвращает структурированный результат и код завершения CLI.
- `TerrainTransaction` выбирает объект, защищает общие данные и группирует изменения в Unity Undo.
- `Surface`, `Brush` и `MaskSystem` переводят координаты и вычисляют область воздействия.
- `TerrainSculptor`, `TerrainPainter` и `VegetationSystem` работают с TerrainData.
- `TerrainAnalyzer`, `TerrainValidator` и `TerrainVisualizer` отвечают за измерения, диагностику и PNG.
- `ReliefGenerator`, `Erosion`, `Geology` и `HierarchicalScatter` формируют рельеф, геологические поля и растительность.
- `TerrainMaterial` назначает шейдер `Shaders/TerrainGeology.shader`.
- `Tests` содержит EditMode-тесты.
