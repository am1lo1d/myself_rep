namespace SE3D.Runtime;

/// <summary>
/// Public entry points for hosts that live outside this assembly.
///
/// The lifecycle methods on <see cref="NcBehaviour"/> are internal on purpose:
/// only the script host should drive them. This bridge exposes exactly those
/// calls to <c>SE3D.ScriptHost</c> without opening them to game code.
/// </summary>
public static class RuntimeBridge
{
    public static void Bind(NcBehaviour behaviour, INcHost host, NcObject self,
        NcGlobals? globals = null)
        => behaviour.Bind(host, self, globals);

    public static void Awake(NcBehaviour behaviour) => behaviour.Awake();
    public static void Start(NcBehaviour behaviour) => behaviour.Start();
    public static void Stop(NcBehaviour behaviour) => behaviour.Stop();
    public static void Update(NcBehaviour behaviour) => behaviour.Update();
    public static void Tick(NcBehaviour behaviour) => behaviour.Tick();
    public static void Enable(NcBehaviour behaviour) => behaviour.Enable();
    public static void Disable(NcBehaviour behaviour) => behaviour.Disable();
    public static void Collision(NcBehaviour behaviour, string tag) => behaviour.Collision(tag);
    public static void Trigger(NcBehaviour behaviour, string tag) => behaviour.TriggerEnter(tag);
    public static void Exit(NcBehaviour behaviour, string tag) => behaviour.TriggerExit(tag);
    public static void Msg(NcBehaviour behaviour, string name) => behaviour.Msg(name);
    public static void Fortime(NcBehaviour behaviour) => behaviour.Fortime();
}
