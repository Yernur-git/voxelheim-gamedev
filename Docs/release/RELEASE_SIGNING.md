# Подписанные release APK и AAB — что сделать владельцу

Ключ подписи (upload key для Google Play) создаёт и хранит только владелец. Ни ключ, ни пароль не попадают в
репозиторий: `*.jks` и `*.keystore` в `.gitignore`, пароль передаётся в Unity только на время одной сборки.

Конвейер проверен 2026-12-11 одноразовым тестовым ключом: Unity собрала проект, Gradle выдал release APK и AAB,
`apksigner verify` и `jarsigner -verify` подтвердили подпись. Тестовый ключ удалён; выпущенных им файлов нет.

## 1. Создать ключ (один раз)

Закройте Unity и выполните в PowerShell из корня репозитория:

```powershell
powershell -ExecutionPolicy Bypass -File Tools\Build\New-UploadKeystore.ps1
```

- Ключ создаётся в `%USERPROFILE%\VoxelheimKeys\voxelheim-upload.jks`, alias `voxelheim-upload`, RSA 2048, срок
  10 000 дней, формат PKCS12 (один пароль для хранилища и ключа).
- `keytool` спросит пароль (дважды) и имя / организацию для сертификата.
- Сразу сохраните `.jks` и пароль в менеджер паролей и сделайте вторую копию. Без них нельзя выпускать обновления под
  этим ключом (при Play App Signing Google может сбросить потерянный upload key, но это долго).

## 2. Собрать подписанные APK и AAB

```powershell
powershell -ExecutionPolicy Bypass -File Tools\Build\Build-AndroidRelease.ps1
```

- Скрипт спросит пароль ключа, запустит одну сборку Unity (`VoxelheimBuild.BuildAndroidReleaseBatch`) и после неё
  удалит пароль из переменных окружения и из временного Gradle-проекта Unity (`Library\Bee\Android`).
- Результат: `Builds\Android\release\Voxelheim-0.1.0-1-release.apk` и `.aab` с файлами `.sha256`; скрипт сам
  проверяет подписи. Лог: `Logs\build-release.log`.
- Версия: `versionName` 0.1.0, `versionCode` 1 (Project Settings → Player). Для каждой новой загрузки в Play Console
  `versionCode` нужно увеличивать.

Если шаг Gradle внутри Unity падает (так бывает только в песочнице агента — см. `Docs/android-build-troubleshooting.md`),
экспортированный проект собирается напрямую: `assembleRelease bundleRelease` в `Library\Bee\Android\Prj\IL2CPP\Gradle`.

## 3. После сборки

Сборка Android в Unity попутно меняет `Assets/Settings/*_RPAsset.asset` и создаёт `Assets/Resources/PerformanceTest*`
(служебные файлы пакетов). Коммитить их не нужно:

```powershell
git checkout -- Assets/Settings
```

```powershell
Remove-Item -Recurse -Force Assets\Resources, Assets\Resources.meta
```

Проверено 2026-12-11: после release-сборки `ProjectSettings/ProjectSettings.asset` не меняется (путь к ключу не
сохраняется).

## 4. Что не делаем

Ничего не загружаем в Google Play и не публикуем. Реклама в сборке — только тестовые ID Google.
