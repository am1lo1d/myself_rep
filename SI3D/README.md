# SI3D - Super Easy 3D

<p align="center">
  <img src="docs/editor-preview.png" alt="SI3D editor" width="900">
</p>

3D-движок и редактор, в котором создавать игры должно быть до смешного просто.

Текущий статус: **M4 - игровой режим**. Работает splash-окно, Unity-подобный
интерфейс, нативный OpenGL-вьюпорт с мешами/материалами/светом/тенями,
иерархия трансформов, scene graph с JSON, компилятор скриптов `.nc → C#`
и play-режим с физикой и вводом.

## Сборка

Требования: Windows 10/11, Visual Studio 2022 (C++ workload), .NET 9 SDK.

```powershell
.\build.ps1          # собрать всё -> bin\SI3D.exe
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
bin\nc\si3dnc.exe build examples\Player.nc
```

Язык описан в [docs/NC-LANGUAGE.md](docs/NC-LANGUAGE.md).

## Структура

Подробно - в [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

- `engine/` - ядро на C++ (сцена, рендер)
- `native/launcher/` - `SI3D.exe`: splash-окно, запуск редактора
- `editor/SI3D.Editor/` - интерфейс редактора (C# / WPF)
- `nc/` - компилятор языка скриптов (`.nc → C#`)
- `runtime/SI3D.Runtime/` - рантайм скриптов
- `examples/` - примеры скриптов
- `projects/` - проекты пользователей
