# Изменения проекта и языка nc

Здесь фиксируются версии проекта и патчи языка. Версию задаёт автор
проекта; формат: `SE3D.<major><minor>lc<patch>`.

---

## SE3D.01lc1 - текущая версия

- Название проекта: **SE3D** (Super Easy 3D).
- Версия проекта: **SE3D.01lc1**.
- Версия в коде: `engine/include/se3d/version.h`.
- Версия в интерфейсе: статусбар редактора и splash-окно.
- Версия в файле проекта: `se3d.dll` собран из `se3d.cpp`, API с префиксом
  `se3d_`.
- Все упоминания старого имени заменены на SE3D, файлы и папки переименованы.

### Язык nc в этой версии

Первый патч языка по запросу в `docs/changes.md`.

### Секции и события

- `settings.base { }` упрощён до `settings { }`.
- События жизненного цикла остались с префиксом: `on_start`, `on_stop`,
  `on_update`, `on_tick`, `on_enable`, `on_disable`.
- События столкновений потеряли `on`: `collision(tag.x)`, `trigger(tag.x)`,
  `exit(tag.x)`.
- Сигналы: `on_signal(x)` стало `msg(x)`.
- Таймер: `on_timer(n)` / `on_time` стало `fortime(n)`.
- Весь ввод собран в `catch(...)`:
  - `on_btn(клавиша, тип)`
  - `on_mbtn(клавиша1, клавиша2, ...)`
  - `on_mouse(кнопка, тип)`
  - `move_mouse_start`, `move_mouse_stop`
  - типы ввода: `click`, `hold`, `release`
- `for_each(tag.x)` и `loop(n)` вместо `repeat(n)`.

### Действия

- `transform` теперь задаёт режим и пространство:
  - `transform(static.out, pos(...))` - установить в мире
  - `transform(static.self, pos(...))` - установить локально
  - `transform(move.out, pos(...))` - сдвинуть в мире
  - `transform(move.self, pos(...))` - сдвинуть локально
  - без указания пространства считается `out`
- `pos` принимает компоненты явно: `pos(0, 100, 0)` вместо `pos.x(100)`.
- `look_at(...)` убран, вместо него `main_cam(look(объект))`.
- `move_cam(...)` для поворота камеры.
- `move` и `jump` двигают вдоль взгляда `main_cam`.
- `play/stop` разделены на `anim.play`, `anim.stop`, `sound.play`, `sound.stop`.
- `print(...)` стало `console(...)`.
- `signal(...)` стало `msg(...)`.
- `fn name()` стало `func name() {}`.

### Переменные

- Все переменные глобальные по умолчанию.
- Явная область видимости:
  - `name.public` - видна всему проекту
  - `name.private` - видна только этому скрипту
- При совпадении имени переменной и объекта сцены приоритет у объекта.

### Камера и привязка

- `settings { main_cam(Имя) }` - обязательная привязка камеры. Без неё игра не
  запускается.
- `settings { link(Объект) }` - привязка скрипта к объекту, двусторонняя с
  инспектором: правка в инспекторе меняет строку, правка строки меняет
  инспектор, удаление строки снимает привязку.

### Циклы

- `while` работает без `wait`, выполняется каждый кадр.
- Движок ограничивает число итераций, чтобы не повесить игру.

### Что сделано в коде

- `nc/Ast.cs` - новые секции: `NcSceneObjSection`, `NcCatchSection`,
  `NcContactSection`, `NcMsgSection`, `NcFortimeSection`, `NcFuncSection`,
  `NcEventSection`, `NcReturnStatement`.
- `nc/Parser.cs` - разбор новых секций, триггеров `catch`, `func`, `return`,
  `loop`.
- `nc/CodeGenerator.cs` - генерация под новые действия, режимы `transform`,
  видимость переменных, `anim`/`sound` как пространства имён, привязки
  `main_cam` и `link`.
- `runtime/SE3D.Runtime` - `TransformRequest`, `TransformMode`, `CoordSpace`,
  `NcVars` с `public`/`private`, `INcHost` с вводом и камерой,
  пространства `anim`, `sound`, `time`.
- `examples/Player.nc`, `examples/CoinCollector.nc` - переписаны под 0.2.
- `nc/Tests` - 10 тестов, включая режимы `transform`, видимость и функции.
- `nc/Samples` - контракт-тест: сгенерированный C# обязан компилироваться.

### Диагностика

- `NC0109` - неизвестный триггер внутри `catch`.
- Остальные коды без изменений.

---

## SE3D.01 - первая версия

Исходная спецификация: `settings.base`, `on_action(state.start)`,
`transform(pos.x(100))`, `on_btn`, `on_signal`, `initc`, `use`.
