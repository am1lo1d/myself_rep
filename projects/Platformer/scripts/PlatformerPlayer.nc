// Platformer player, nc 0.2.
//
// Movement and jumping are handled by the engine controller, so this script
// focuses on game rules: coins, score, the goal and a little feedback.
//
// Shows: scene_obj declarations, settings with main_cam and link, variables
// with public/private visibility, trigger, msg, fortime, func, console, tags.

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

func report_score() {
    console("score is " + score.public);
}

on_start {
    score.public = 0;
    coins_left.private = 6;
    finished.private = 0;
    console("--- SE3D Platformer ---");
    console("WASD to move, Space to jump");
    console("Collect all 6 coins, then reach the green gate");
}

trigger(tag.coin) {
    // The engine reports proximity contacts; hide the coin and count it.
    set_active(Coin_01, false);
    score.public += 10;
    coins_left.private -= 1;

    console("coin picked up");

    if (coins_left.private <= 0) {
        msg(all_coins);
    }
}

msg(all_coins) {
    console("All coins collected! The gate is open.");
    set_active(Gate, true);
}

trigger(tag.goal) {
    if (finished.private == 0) {
        finished.private = 1;
        console("LEVEL COMPLETE");
        report_score();
    }
}

fortime(5) {
    // Gentle reminder every five seconds while coins remain.
    if (coins_left.private > 0 and finished.private == 0) {
        console("coins left: " + coins_left.private);
    }
}
