// Camera look, nc 0.2.
//
// Hold the right mouse button to grab the mouse and look around.

scene_obj {
    tag camera;
}

settings {
    action_rate = 60;
    link(MainCamera);
}

on_start {
    console("camera: hold RMB to look around");
}

catch(on_mouse(mouse.right, click)) {
    move_mouse_start();
}

catch(on_mouse(mouse.right, release)) {
    move_mouse_stop();
}
