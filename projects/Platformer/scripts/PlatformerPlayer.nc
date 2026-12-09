// Platformer player, nc 0.2.
//
// Movement and jumping are engine controller features. This script shows the
// engine's script capabilities: variables, conditions, triggers, signals,
// timers, functions and the UI overlay.

scene_obj {
    tag coin;
    tag goal;
    signal level_complete;
}

settings {
    action_rate = 60;
    main_cam(MainCamera);
    link(Player);
}

initc {
    private int _coinsPicked = 0;
    private int _totalCoins = 1;
    private int _finished = 0;
}

func report_score() {
    console("score is " + score.public);
}

on_start {
    score.public = 0;
    console("--- SE3D Platformer ---");
    console("WASD to move, Space to jump");
    console("Collect the coin, then reach the green gate");
}

on_update {
    // UI overlay: score, coin counter and a progress bar. This is engine UI,
    // not part of the game rules; any project can draw the same way.
    // UI overlay drawn by the engine: scale is in pixels per font pixel, so a
    // scale of 2 is a 10x14 character.
    ui.panel(16, 16, 280, 108, rgba(0, 0, 0, 0.55));
    ui.label(34, 30, "SCORE", 1.5, rgba(0.75, 0.8, 0.9, 1));
    ui.label(34, 50, score.public, 2.0, rgba(1, 1, 1, 1));
    ui.label(34, 86, "COINS", 1.5, rgba(0.75, 0.8, 0.9, 1));
    ui.label(130, 86, _coinsPicked, 1.5, rgba(1, 0.85, 0.3, 1));
}

trigger(tag.coin) {
    if (_finished == 0) {
        _coinsPicked += 1;
        score.public += 10;
        console("coin picked up");
        set_active(Coin_01, false);
        msg(all_coins);
    }
}

msg(all_coins) {
    console("Gate opened!");
    set_active(Gate, true);
}

trigger(tag.goal) {
    if (_finished == 0) {
        _finished = 1;
        console("LEVEL COMPLETE");
        report_score();
    }
}
