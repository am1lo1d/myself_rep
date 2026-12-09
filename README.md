# SE3D - Super Easy 3D

<p align="center">
  <img src="docs/editor-preview.png" alt="SE3D editor" width="900">
</p>

3D-движок и редактор, в котором создавать игры должно быть до смешного просто.

**Версия: SE3D.01lc2e8**

Готово: splash-окно, Unity-подобный интерфейс, нативный OpenGL-вьюпорт с
мешами/материалами/светом/тенями, иерархия трансформов, scene graph с JSON,
компилятор скриптов `.nc -> C#` и play-режим с физикой и вводом.

## Сборка

Требования: Windows 10/11, Visual Studio 2022 (C++ workload), .NET 9 SDK.

```powershell
.\build.ps1          # собрать всё -> bin\SE3D.exe
.\run.ps1            # собрать и запустить
```

Отдельно:

```powershell
.\build.ps1 -Target native   # только лаунчер + ядро
.\build.ps1 -Target editor   # только редактор
.\build.ps1 -Target nc       # компилятор nc + тесты + примеры
```

## Скрипты на nc

```nc
scene_obj {
    tag player;
}

settings {
    action_rate = 60;
    main_cam(MainCamera);
    link(Player);
}

on_start {
    console("поехали");
}

catch(on_btn(kb.W, hold)) {
    transform(move.out, pos(0, 0, 1));
}

initc {
    private float _speed = 5f;
}
```

Компиляция:

```powershell
bin\nc\se3dnc.exe build examples\Player.nc
```

Язык описан в [docs/NC-LANGUAGE.md](docs/NC-LANGUAGE.md).

## Структура

Подробно - в [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

- `engine/` - ядро на C++ (сцена, рендер, рантайм)
- `native/launcher/` - `SE3D.exe`: splash-окно, запуск редактора
- `editor/SE3D.Editor/` - интерфейс редактора (C# / WPF)
- `player/SE3D.Player/` - автономный игрок для собранной игры
- `scripts/` - компилятор nc, хост скриптов и проверки
- `runtime/SE3D.Runtime/` - рантайм скриптов
- `examples/` - примеры скриптов
- `projects/` - проекты пользователей

## Сборка игры

```powershell
.\tools\pack.ps1 -Project .\projects\SampleScene -Output .\dist\SampleScene
```

В редакторе: **File -> Build Game...**. Результат - папка с `SE3D.Player.exe`,
движком и проектом. Запускается без редактора.
