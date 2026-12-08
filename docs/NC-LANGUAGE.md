# nc - native c

**Версия проекта: SE3D.01lc2e1**
Язык: nc 0.2 (первый патч языка)
Статус реализации: полностью реализовано

> Единственный авторитетный документ по языку. Версии и патчи фиксируются в
> `docs/changes.md`.

---

## 1. Философия

`nc` - не "ещё один язык программирования". Это способ записать игровую логику
так, чтобы её понял человек, который никогда не программировал, и при этом не
упереться в потолок.

1. **Простое - в одну строку.** `transform(move.out, pos(0, 0, 1))`.
2. **Ноль лишних символов.** `;`, `{ }` и отступы опциональны там, где граница
   однозначна.
3. **Всегда есть выход в C#.** `initc { }` и `csharp { }` - полный C#.

`.nc` компилируется в C#, который собирается обычным `dotnet build`.

---

## 2. Файл и секции

```nc
scene_obj {
    tag coin;
    signal door_open;
}

settings {
    action_rate = 60;
    main_cam(MainCamera);
    link(Player);
}

func jump_twice() {
    jump(8);
    wait(0.2);
    jump(8);
}

on_start {
    console("ready");
}

catch(on_btn(kb.W, hold)) {
    transform(move.out, pos(0, 0, 1));
}

initc {
    private float _cooldown;
}
```

| Секция | Назначение |
|---|---|
| `scene_obj { }` | Объявления: теги и сигналы проекта. |
| `settings { }` | Настройки: частота, привязка камеры и объекта. |
| `func имя(параметры) { }` | Пользовательская функция. |
| `on_start / on_stop / on_update / on_tick / on_enable / on_disable` | События жизненного цикла и времени. |
| `catch(...) { }` | События ввода. |
| `collision(tag) / trigger(tag) / exit(tag)` | Столкновения и зоны. |
| `msg(имя) { }` | Свои сообщения (сигналы). |
| `fortime(секунды) { }` | Периодический таймер. |
| `initc { }` | Сырой C# на уровне класса. |

Порядок любой. Комментарии: `// ...`, `/* ... */`.

---

## 3. scene_obj - объявления

```nc
scene_obj {
    tag coin;
    tag wall;
    signal door_open;
}
```

- Теги и сигналы **глобальны для проекта**.
- Проверяются на этапе компиляции: опечатка `tag.coni` - ошибка.
- Дают автодополнение в редакторе.

---

## 4. settings - настройки

```nc
settings {
    action_rate = 60;
    gravity = 9.81;
    main_cam(MainCamera);
    link(Player);
}
```

| Ключ | Тип | По умолчанию | Смысл |
|---|---|---|---|
| `action_rate` | число | 60 | Частота `on_tick`, раз/сек. |
| `gravity` | число | 9.81 | Гравитация мира. |
| `main_cam(объект)` | объект | - | **Обязательная** привязка камеры. |
| `link(объект)` | объект | - | Объект, к которому привязан скрипт. |

### main_cam

Обязательная привязка камеры: без неё игра не запустится.

- Есть глобальная сетка координат и сетка координат каждого объекта.
- `main_cam` задаёт точку взгляда, относительно которой считаются векторы
  движения. `transform(move.out, ...)` идёт вдоль взгляда камеры.
- Отдельные методы для камеры: `main_cam(look(obj))`, `move_cam(...)`.

### link

Привязка скрипта к объекту:

- В инспекторе выбирается объект - в `settings` **автоматически** появляется
  `link(Имя)`.
- Удалил строку - привязка слетает.
- Поменял объект - меняется и в инспекторе (и наоборот).

---

## 5. События

**Только события. Никаких опросов вроде `if (pressed_btn(kb.W))`.**

### 5.1 Жизненный цикл

| Событие | Когда |
|---|---|
| `on_start { }` | Один раз при старте. |
| `on_stop { }` | При остановке. |
| `on_enable { }` / `on_disable { }` | Включение/выключение объекта. |

### 5.2 Время

| Событие | Когда |
|---|---|
| `on_update { }` | Каждый кадр. |
| `on_tick { }` | Фиксированный шаг, `action_rate` раз/сек. |

### 5.3 Ввод через catch

Всё, что связано с вводом, живёт в `catch`. Один `catch` может держать
несколько триггеров - тело выполнится, если сработал любой.

```nc
catch(on_btn(kb.W, hold)) {
    transform(move.out, pos(0, 0, 1));
}

catch(on_btn(kb.Space, click), on_btn(kb.Enter, click)) {
    jump(8);
}
```

Триггеры:

| Триггер | Смысл |
|---|---|
| `on_btn(клавиша, тип)` | Одна клавиша клавиатуры. |
| `on_mbtn(клавиша1, клавиша2, ...)` | Несколько клавиш одновременно. |
| `on_mouse(кнопка, тип)` | Кнопка мыши. |
| `move_mouse_start` | Захват движения мыши. |
| `move_mouse_stop` | Отвязка захвата. |

Типы ввода (второй параметр):

| Тип | Смысл |
|---|---|
| `click` | Нажатие в этом кадре. |
| `hold` | Удержание. |
| `release` | Отпускание. |

Идентификаторы клавиш: `kb.A` ... `kb.Z`, `kb.Space`, `kb.Enter`, `kb.Shift`,
`kb.Up`, `kb.Down`, `kb.Left`, `kb.Right`.
Мышь: `mouse.left`, `mouse.right`, `mouse.middle`, `mouse.move`.

Поворот камеры мышью:

```nc
catch(on_mouse(mouse.move, hold)) {
    move_cam(catch(on_mouse(mouse.move)));
}
```

### 5.4 Столкновения - без "on"

```nc
collision(tag.wall) { }
trigger(tag.coin) { }
exit(tag.zone) { }
```

### 5.5 Свои сообщения - msg

```nc
msg(door_open) {
    set_active(door, true);
}
```

Отправка: `msg(door_open)`.

### 5.6 Таймер - fortime

```nc
fortime(2) {
    spawn(coin, pos(0, 1, 0));
}
```

---

## 6. Действия

### 6.1 transform - режим и пространство

```nc
transform(static.out, pos(0, 1, 0));   // поставить (мир)
transform(static.self, pos(0, 1, 0));  // поставить (локально)
transform(move.out, pos(0, 0, 1));     // сдвинуть (мир)
transform(move.self, pos(0, 0, 1));    // сдвинуть (локально)
```

| Часть | Значение |
|---|---|
| `static` | Установить значение. |
| `move` | Прибавить значение. |
| `out` | Мировые координаты (по умолчанию). |
| `self` | Локальные координаты объекта. |

Пространство можно не писать: `transform(static, pos(...))` = `out`.

Позиция задаётся явно: `pos(0, 100, 0)`, а не `pos.x(100)`.

### 6.2 Движение

```nc
move(forward, 5);        // м/с, вдоль взгляда main_cam
jump(8);
main_cam(look(door));    // камера смотрит на объект
```

`look(...)` возвращает координаты объекта.

Скорости в **метрах в секунду**, движок учитывает deltaTime.

### 6.3 Объекты

```nc
spawn(coin, pos(0, 1, 0));
destroy(self);
set_active(door, false);
```

### 6.4 Анимация и звук

```nc
anim.play("walk");
anim.stop("walk");
sound.play("hit");
sound.stop("hit");
```

### 6.5 Сигналы и время

```nc
msg(door_open);
wait(0.5);
```

### 6.6 Прочее

```nc
console("hello");
highlight(self);
```

### 6.7 Свои функции

```nc
func boost() {
    transform(move.out, pos(0, 0, 50));
    console("boost!");
}

catch(on_btn(kb.Shift, click)) {
    boost();
}
```

---

## 7. Значения и типы

| Тип | Пример |
|---|---|
| число | `100`, `-2.5` |
| строка | `"Player"` |
| булево | `true`, `false` |
| позиция | `pos(1, 0, 0)` |
| вектор | `vec(1, 0, 0)` |
| цвет | `color(1, 0.5, 0)` |
| объект | `door`, `self` |
| тег | `tag.coin` |
| сигнал | `door_open` |

Арифметика: `+ - * /`.

---

## 8. Переменные - глобальные по умолчанию

Любое присваивание создаёт переменную. По умолчанию она **глобальная**
(видна всему проекту).

```nc
on_start {
    score = 0;
}

trigger(tag.coin) {
    score += 1;
}
```

Явная область видимости:

```nc
score.public = 0;    // весь проект (то же, что по умолчанию)
hp.private = 3;      // только этот скрипт
```

Приоритет при совпадении имён: **объект важнее** переменной. Если в сцене есть
объект `door`, то `door` в коде - это объект.

---

## 9. Функции

```nc
func jump_twice() {
    jump(8);
    wait(0.2);
    jump(8);
}

func heal(amount) {
    hp.public += amount;
    if (hp.public > 100) { hp.public = 100; }
    return hp.public;
}
```

- `func имя(параметры) { }`, параметры без типов.
- `return значение;` - да, работает.
- Видят все переменные и действия.

---

## 10. Условия и выражения

```nc
if (score >= 5) {
    console("victory");
} elif (score >= 3) {
    console("almost");
} else {
    console("keep going");
}
```

- Сравнения: `== != < > <= >=`
- Логика словами: `and`, `or`, `not` (и `&& || !`)
- Скобки для группировки.

---

## 11. Циклы

```nc
loop(5) {
    spawn(coin, pos(rand(-5, 5), 1, rand(-5, 5)));
}

for_each(tag.enemy) {
    set_active(self, false);
}

while (hp.public > 0) {
    hp.public += -1;
}
```

- `loop(N)` - ровно N раз.
- `for_each(tag.X)` - по всем объектам тега.
- `while` - **без wait**, выполняется каждый кадр (движок ограничивает итерации,
  чтобы не повесить игру).

---

## 12. C#: initc и csharp

```nc
initc {
    private float _cooldown = 0f;

    private void Throw() {
        console("throw");
    }
}

catch(on_btn(kb.F, click)) {
    csharp {
        _cooldown = 0.5f;
        Throw();
    }
}
```

- `initc` - поля и методы класса.
- `csharp { }` - код на месте, видит переменные и поля.
- Выход в C# гарантирован.

---

## 13. Привязка скрипта к объекту

Привязка **явная в инспекторе**, но связана с кодом:

- Выбрал объект в инспекторе - в `settings` появилось `link(Player)`.
- Удалил строку `link(...)` - привязка снимается.
- Поменял привязку в инспекторе - строка обновляется.
- В отличие от Unity, привязку можно менять и в редакторе, и в коде.

---

## 14. Жизненный цикл выполнения

```
1. Загрузка сцены
2. Проверка main_cam (без неё запуск невозможен)
3. Для каждого скрипта: on_start
4. Каждый кадр:   on_update
   Каждый тик:    on_tick, action_rate раз/сек
5. События ввода/коллизий/сообщений - по мере возникновения
6. Остановка: on_stop
```

---

## 15. Единицы и соглашения

| Величина | Единица |
|---|---|
| расстояние | метр |
| скорость | м/с |
| время | секунда |
| углы | градусы |
| частота | Гц |
| цвет | 0..1 |

Имена: переменные и функции - `snake_case`, теги и сигналы - `snake_case`.

---

## 16. Ошибки компилятора

```
Player.nc:14:9: error NC0201: expected ')' to close 'on_btn('
    hint: the parenthesis opened at column 8 is never closed
```

| Код | Смысл |
|---|---|
| NC0100 | неизвестная секция |
| NC0103 | неизвестное событие |
| NC0201 | пропущена скобка |
| NC0202 | незакрытый блок |
| NC0203 | неверная левая часть присваивания |
| NC0205 | неожиданный токен |
| NC0109 | неизвестный триггер в catch |

---

## 17. Компиляция

```
Player.nc
   |  Lexer
   |  Parser     AST + диагностика
   |  Generator  C#-класс NcBehaviour
   v
Player.g.cs  ->  dotnet build  ->  Player.dll  ->  SE3D.Runtime
```

CLI: `se3dnc build|check|tokens файл.nc`.

---

## 18. Полный пример

```nc
scene_obj {
    tag coin;
    tag door;
    signal all_coins;
}

settings {
    action_rate = 60;
    main_cam(MainCamera);
    link(Player);
}

func collect() {
    score.public += 1;
    picked.private += 1;
    console("coins: " + score.public);
}

on_start {
    score.public = 0;
    picked.private = 0;
    health.public = 100;
    console("Collect 5 coins");
}

catch(on_btn(kb.W, hold)) {
    transform(move.out, pos(0, 0, 1));
}

catch(on_btn(kb.Space, hold)) {
    jump(8);
}

catch(on_mouse(mouse.left, click)) {
    transform(move.self, rot(0, 90, 0));
}

collision(tag.wall) {
    transform(move.self, pos(0, 0, -1));
}

trigger(tag.coin) {
    destroy(self);
    collect();

    if (score.public >= 5) {
        msg(all_coins);
    }
}

msg(all_coins) {
    set_active(door, true);
    anim.play("door_open");
}

fortime(10) {
    console("ten seconds passed");
}
```

---

## 19. Решения патча 0.1lc1

| # | Вопрос | Решение |
|---|---|---|
| 1-4 | базовые решения | да |
| 5.1 | жизненный цикл | события без изменений |
| 5.2 | время | `on_update`, `on_tick` |
| 5.3 | ввод | `catch(on_btn(...))`, `on_mbtn`, `on_mouse`, `move_mouse_start/stop` |
| 5.4 | коллизии | `collision()`, `trigger()`, `exit()` без `on` |
| 5.5 | сигналы | `msg()` |
| 5.6 | таймер | `fortime()` |
| 6 | координаты | глобальные `out` и локальные `self`, относительно `main_cam` |
| 6.1 | transform | `transform(static/move + .out/.self, pos(...))` |
| 6.2 | движение | `move`, `jump`, `main_cam(look(obj))`, `move_cam(...)` |
| 6.3 | объекты | без изменений |
| 6.4 | анимация/звук | `anim.play/stop`, `sound.play/stop` |
| 6.5 | сигналы | `msg` |
| 6.6 | вывод | `console(...)` |
| 6.7 | функции | `func name() {}` |
| 7 | типы | без изменений |
| 8 | переменные | глобальные по умолчанию, `.public` / `.private`, объект важнее |
| 9 | функции | `func`, `return` |
| 10 | условия | без изменений |
| 11 | циклы | `loop(...)`, `while` без wait |
| 12 | C# | да |
| 13 | привязка | инспектор + `link()` в `settings`, двусторонняя |
| 14-20 | прочее | решения выше |
