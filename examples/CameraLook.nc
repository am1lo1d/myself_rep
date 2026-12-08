// Camera and mouse example, nc 0.2.
// Hold the left mouse button to grab the mouse, then move it to turn the camera.
//
// move_mouse_start / move_mouse_stop are actions, so they are written as calls.

scene_obj {
    tag camera;
}

settings {
    action_rate = 60;
    link(MainCamera);
}

on_start {
    console("camera ready: hold LMB to look around");
}

catch(on_mouse(mouse.left, click)) {
    move_mouse_start();
}

catch(on_mouse(mouse.left, release)) {
    move_mouse_stop();
}

catch(on_mouse(mouse.right, click)) {
    main_cam(look(Player));
}
