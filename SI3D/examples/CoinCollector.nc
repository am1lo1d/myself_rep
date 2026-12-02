// Coin collector, nc 0.2 syntax.
// Shows events without the "on" prefix, messages, timers and visibility.

scene_obj {
    tag coin;
    tag door;
    signal all_coins;
    signal door_open;
}

settings {
    action_rate = 30;
}

fortime(5) {
    console("tick");
}

on_start {
    score.public = 0;
    picked.private = 0;
    console("Collect 5 coins!");
}

trigger(tag.coin) {
    destroy(self);

    score.public += 1;
    picked.private += 1;

    if (score.public >= 5) {
        msg(all_coins);
        console("Victory!");
    } elif (score.public >= 3) {
        console("Getting there");
    } else {
        console("Keep going");
    }
}

collision(tag.wall) {
    transform(move.self, pos(0, 0, -1));
}

msg(all_coins) {
    set_active(door, true);
    console("Door opened");
    anim.play("door_open");
}
