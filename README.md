# Voxelheim

Open-world voxel fantasy RPG. Unity + URP, основная платформа — Android, позже Windows и iOS.

## Что в игре (MVP, этап финальной полировки)

- Главное меню — живая 3D-сцена: вечерний лагерь, человек, эльф и орк у костра; выбор расы в той же сцене.
- Три расы (человек — универсальный; эльф: магия +20 %, физика −20 %; орк — наоборот), две фракции, деревня Оукхоллоу,
  квесты, ресурсы, торговля, подземелье из трёх этажей с мини-боссом и финальным боссом, экран победы.
- Меч (быстрые комбо), топор (медленные мощные удары), посох (магические снаряды), огненный шар и лечение.
- Мобильное управление: джойстик, кнопки атаки, магии, прыжка, кувырка и контекстного взаимодействия; safe area.
- HUD, инвентарь (вещи / персонаж / прокачка), настройки (графика Low/Medium/High, FPS, звук, управление, язык,
  сохранения), пауза, смерть, торговец. Языки: English, Русский, Қазақша.
- Оригинальная музыка и звуки, плавная смена музыки по месту и бою.
- Добровольная реклама за награду (AdMob, только тестовые ID; SDK не установлен — см. `Assets/_Project/Services/Ads/ADMOB_SETUP.md`).
- Локальные сохранения: JSON с версией, резервная копия, повреждённый файл не удаляется.

## Материалы для защиты

| Документ | Что внутри |
|---|---|
| [Docs/ARCHITECTURE.md](Docs/ARCHITECTURE.md) | Архитектура как она есть: сборки, сцены, контракты, потоки |
| [Docs/DECISIONS.md](Docs/DECISIONS.md) | Решения, использование AI, реальные ошибки AI и исправления |
| [Docs/release/TEAM_AND_DEMO_PLAN.md](Docs/release/TEAM_AND_DEMO_PLAN.md) | Обязанности участников и план индивидуальной демонстрации |
| [Docs/release/TEST_RESULTS.md](Docs/release/TEST_RESULTS.md) | Результаты автоматических тестов |
| [Docs/release/PROFILING.md](Docs/release/PROFILING.md) | Профилирование до/после (редактор, не Android) |
| [Docs/release/ANDROID_DEVICE_CHECKLIST.md](Docs/release/ANDROID_DEVICE_CHECKLIST.md) | Ручная проверка на трёх телефонах (пока не выполнена) |
| [Docs/release/STORE_LISTING.md](Docs/release/STORE_LISTING.md) | Черновик страницы Google Play |
| [Docs/release/PRIVACY_POLICY.md](Docs/release/PRIVACY_POLICY.md) | Политика конфиденциальности (черновик) |
| [Docs/release/PRESENTATION.md](Docs/release/PRESENTATION.md) | Материал для 8–10 слайдов |
| [Docs/THIRD_PARTY_NOTICES.md](Docs/THIRD_PARTY_NOTICES.md) | Сторонние ассеты и лицензии |

Видео, скриншоты и сборки хранятся вне репозитория, в папке `Voxelheim-defense` (у лида).

## Что нужно установить

| Инструмент | Версия | Зачем |
|---|---|---|
| Unity Editor | **6000.6.0f1** (ровно эта, через Unity Hub) | проект зафиксирован в `ProjectSettings/ProjectVersion.txt` |
| Модуль Android Build Support | с OpenJDK и Android SDK & NDK Tools | сборка APK |
| Git + **Git LFS** | любая актуальная | модели, текстуры, звук хранятся в LFS |
| Blender | 5.2 (по желанию) | исходники моделей и генераторы в `Tools/Blender` |

Другая версия Unity откроет проект с апгрейдом и изменит десятки файлов — так не делаем. Обновление Unity решается всей командой.

## Первое клонирование

```powershell
git lfs install
git clone https://github.com/Dazulet/Voxelheim.git C:\UnityProjects\Voxelheim
cd C:\UnityProjects\Voxelheim
git lfs ls-files
```

`git lfs ls-files` должен показать `*.fbx` и `*.blend`. Если `git lfs install` забыли до клонирования — выполните его и затем `git lfs pull`, иначе вместо моделей будут текстовые указатели LFS и Unity не сможет их импортировать.

Откройте папку через Unity Hub → Add → `6000.6.0f1`. Первое открытие долгое: Unity создаёт `Library/` (несколько ГБ, в Git не попадает). Игра — `Assets/_Project/Scenes/Game.unity` (меню и лагерь подгружаются сами). Пересобрать весь генерируемый контент: меню **Voxelheim → Integration → Build Game Content**.

## Структура

```
Assets/_Project/        всё наше: Core (общие контракты), Art, Editor, Input, Scenes, папки систем
Assets/Settings/        URP: Low / Medium / High_RPAsset (Android по умолчанию Medium, ПК — High)
Art/Source/             исходники для DCC (.blend), вне Assets — Unity их не импортирует
Tools/Blender/          Python-скрипты Blender, запускаются без интерфейса
Docs/                   документация команды
Builds/, Library/, Logs/, UserSettings/   локальные, игнорируются Git
```

## Документы команды

- [Docs/GDD.md](Docs/GDD.md) — дизайн игры и объём экзаменационного релиза.
- [Docs/ARCHITECTURE_AND_PLAN.md](Docs/ARCHITECTURE_AND_PLAN.md) — архитектура и план.
- [Docs/SHARED_CONTRACTS.md](Docs/SHARED_CONTRACTS.md) — общие интерфейсы `Voxelheim.Core` и правила взаимодействия систем.
- [Docs/OWNERSHIP.md](Docs/OWNERSHIP.md) — кто какие папки и файлы ведёт.

## Правила работы с Git

- Каждый ассет коммитится **вместе с его `.meta`**. Потерянный `.meta` = новый GUID = сломанные ссылки в сценах и префабах.
- Перемещайте и переименовывайте ассеты только внутри Unity (окно Project), не в Проводнике.
- Сериализация — Force Text, мета-файлы — Visible (уже настроено). Сцены и префабы — текстовый YAML; правила слияния — в `.gitattributes`.
- Крупные бинарные форматы автоматически идут в LFS по `.gitattributes`. Новый тип бинарных файлов — сначала добавить в `.gitattributes`.
- Не коммитим: ключи подписи (`*.keystore`, `*.jks`), APK/AAB, `Library/`, `Builds/`, `UserSettings/`, `*.csproj`/`*.sln`.
- Одну сцену одновременно редактирует один человек — слияние сцен работает, но болезненно. Общие объекты выносите в префабы.

## Настройки проекта (кратко)

- Android: IL2CPP, только ARM64, minSdk 26, targetSdk — максимальный установленный, только горизонтальная ориентация.
- Application ID: `com.dazulet.voxelheim`, версия 0.1.0 (versionCode 1).
- Ввод: только новый Input System. Действия — `Assets/_Project/Input/VoxelheimControls.inputactions` (project-wide), схемы Keyboard&Mouse, Gamepad, Touch. C#-обёртка `Voxelheim.Input.VoxelheimControls` генерируется автоматически.
- Пересоздать стартовые настройки, сцену и импорт модели можно через меню **Voxelheim → Setup**.

## Тестовый APK

Меню **Voxelheim → Build → Android Test APK**. Результат: `Builds/Android/Voxelheim-test.apk` (подпись debug-ключом, только для тестов).

Установка на телефон с включённой «Отладкой по USB»:

```powershell
& "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe" install -r Builds\Android\Voxelheim-test.apk
```

Если сборка падает на шаге Gradle с `Unable to establish loopback connection` — см. [Docs/android-build-troubleshooting.md](Docs/android-build-troubleshooting.md).

## Тестовая voxel-модель

```powershell
& "C:\Program Files\Blender Foundation\Blender 5.2\blender.exe" -b --factory-startup --python Tools/Blender/create_voxel_test_asset.py -- --fbx Assets/_Project/Art/Models/Voxel/VoxelTree.fbx --blend Art/Source/Blender/VoxelTree.blend
```

Соглашения: 1 воксель = 1 м, пивот снизу по центру, экспорт FBX с масштабом 1 и осью Y вверх (в Unity без поворота −90° и без ×100).
