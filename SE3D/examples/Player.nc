// Player controller, nc 0.2 syntax.
// Everything here is the "simple" path: no C# required.

scene_obj {
    tag player;
}

settings {
    action_rate = 60;
    main_cam(MainCamera);
    link(Player);
}

initc {
    private float _speed = 5f;
    private int _jumps = 0;
}

func announce() {
    console("player ready");
}

on_start {
    announce();
    health.public = 100;
}

catch(on_btn(kb.W, hold), on_btn(kb.S, hold),
      on_btn(kb.A, hold), on_btn(kb.D, hold)) {
    transform(move.out, pos(0, 0, 1));
}

catch(on_btn(kb.Space, click)) {
    jump(8);
    _jumps += 1;
}

catch(on_mouse(mouse.left, click)) {
    transform(move.self, rot(0, 90, 0));
}
