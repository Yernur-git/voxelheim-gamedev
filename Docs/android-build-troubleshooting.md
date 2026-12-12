# Android-сборка: известные проблемы

## Gradle: `java.io.IOException: Unable to establish loopback connection`

### Симптом

Unity доходит до шага **Building Gradle project** (IL2CPP к этому моменту уже успешно отработал) и падает:

```
* What went wrong:
java.io.IOException: Unable to establish loopback connection
```

В логе демона Gradle (`%USERPROFILE%\.gradle\daemon\9.1.0\daemon-*.out.log`) первопричина:

```
Caused by: java.net.SocketException: Invalid argument: connect
```

APK не создаётся, в `Builds/Android/` пусто.

### Где воспроизвелось

8 декабря 2026 г., Windows 11, Unity 6000.6.0f1 (встроенные OpenJDK и Gradle 9.1.0), сборка в batch-режиме **из изолированного окружения агента Claude Code**. Сборка из обычного окна Unity на машине разработчика пока не проверялась — ожидается, что проблемы там нет.

### Причина

Java 17 на Windows для внутренних каналов (`Selector`, `Pipe`) создаёт AF_UNIX-сокет во временной папке — по умолчанию `%TEMP%`. Если создать сокет в `%TEMP%` нельзя (ограничения песочницы, антивирус, политика безопасности, нестандартные права на папку), падает любой JVM-процесс, использующий NIO, — в том числе Gradle и его демон.

Проверено отдельным тестом на встроенном OpenJDK Unity: без настроек `Selector.open()` падает с этой ошибкой; с `-Djdk.net.unixdomain.tmpdir=<другая папка>` — работает.

### Что НЕ помогает

- **`JAVA_TOOL_OPTIONS` для процесса Unity.** Unity удаляет эту переменную из окружения, с которым запускает Gradle (видно в списке переменных в логе сборки).
- **Флаг только для клиента Gradle.** Если передать `-Djdk.net.unixdomain.tmpdir` лаунчеру, а демону — нет, ошибка переносится в демон: `Could not receive a message from the daemon`.

### Проверенный обход

Unity к моменту ошибки уже экспортировала готовый Gradle-проект. Его можно собрать тем же JDK и тем же Gradle вручную, передав флаг через `JAVA_TOOL_OPTIONS` — без Unity посредине переменную наследуют и лаунчер, и демон.

1. Запустите сборку из Unity как обычно (меню **Voxelheim → Build → Android Test APK**) и дождитесь ошибки. Экспортированный проект останется в `Library\Bee\Android\Prj\IL2CPP\Gradle`.
2. В PowerShell из корня репозитория:

```powershell
$U   = "C:\Program Files\Unity\Hub\Editor\6000.6.0f1\Editor\Data\PlaybackEngines\AndroidPlayer"
$uds = "$PWD\Library\JavaUnixDomainTmp"
New-Item -ItemType Directory -Force $uds | Out-Null
$env:JAVA_TOOL_OPTIONS = "-Djdk.net.unixdomain.tmpdir=$uds"
Push-Location Library\Bee\Android\Prj\IL2CPP\Gradle
& "$U\OpenJDK\bin\java.exe" -classpath "$U\Tools\gradle\lib\gradle-launcher-9.1.0.jar" org.gradle.launcher.GradleMain "-Dorg.gradle.jvmargs=-Xmx4096m" assembleRelease
& "$U\OpenJDK\bin\java.exe" -classpath "$U\Tools\gradle\lib\gradle-launcher-9.1.0.jar" org.gradle.launcher.GradleMain --stop
Pop-Location
Remove-Item Env:JAVA_TOOL_OPTIONS
Copy-Item Library\Bee\Android\Prj\IL2CPP\Gradle\launcher\build\outputs\apk\release\launcher-release.apk Builds\Android\Voxelheim-test.apk
```

Команда Gradle — та же, что запускает сама Unity (её видно в логе сборки по строке `Starting: ...GradleMain`). Если версия Unity или Gradle изменится — возьмите путь к `gradle-launcher-*.jar` оттуда.

Результат 8 декабря 2026 г.: `BUILD SUCCESSFUL in 7m 33s`, APK 28,4 МБ, `arm64-v8a`, пакет `com.dazulet.voxelheim`, подпись debug-ключом.

### Важно

- Переменная задаётся **только для текущего окна PowerShell**. Не прописывайте `JAVA_TOOL_OPTIONS` в системные переменные — она влияет на все Java-программы и на каждом запуске печатает `Picked up JAVA_TOOL_OPTIONS`.
- `Library\JavaUnixDomainTmp` лежит в `Library/` и в Git не попадает.
- Обход повторяет только шаг Gradle. Если менялись сцены, скрипты или настройки — сначала снова запустите сборку из Unity, чтобы она заново экспортировала проект.
- Если ошибка появляется в обычном окне Unity на вашей машине — проверьте права на `%TEMP%` и исключения антивируса, и сообщите команде.
