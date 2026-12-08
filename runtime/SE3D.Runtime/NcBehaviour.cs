namespace SE3D.Runtime;

/// <summary>
/// Host surface every nc script talks to. The editor / game runtime implements
/// this interface; generated code only calls into it, so scripts stay testable
/// with a fake host and the engine can change underneath.
/// </summary>
public interface INcHost
{
    void Console(string message);

    /// <summary>Transform in world or local space, absolute or relative.</summary>
    void Transform(NcObject self, TransformRequest request);

    void Move(NcObject self, Direction direction, float speed);
    void Jump(NcObject self, float force);

    /// <summary>Look direction of an object, used by <c>main_cam(look(obj))</c>.</summary>
    Vector3 Look(NcObject target);
    void MoveCam(Vector3 direction);

    NcObject? Spawn(string prefab, float x, float y, float z);
    void Destroy(NcObject target);
    void SetActive(NcObject target, bool active);

    void AnimPlay(NcObject self, string clip);
    void AnimStop(NcObject self, string clip);
    void SoundPlay(NcObject self, string sound);
    void SoundStop(NcObject self, string sound);

    void Highlight(NcObject target);
    void SendMessage(string name);
    void Wait(float seconds);

    IReadOnlyList<NcObject> Query(string tagName);
    NcObject Find(string name);
    bool Exists(NcObject target);
    bool Touching(NcObject self, string tagName);

    // Input state, filled by catch() triggers.
    bool InputHeld(string keyOrButton);
    bool InputPressed(string keyOrButton);
    bool InputReleased(string keyOrButton);

    /// <summary>Grab or release the mouse for camera and look scripts.</summary>
    void GrabMouse(bool grabbed);

    float MouseDeltaX { get; }
    float MouseDeltaY { get; }

    float DeltaTime { get; }
    float Time { get; }
}

/// <summary>
/// Base class of every compiled nc script. The generator emits overrides of the
/// callbacks it needs; the base class routes host calls and holds per-script
/// state.
/// </summary>
public abstract class NcBehaviour
{
    public INcHost Host { get; internal set; } = new NullNcHost();

    public NcObject Self { get; internal set; } = new(0);

    public NcSettings Settings { get; } = new();

    public NcGlobals Globals { get; } = new();

    public NcVars Vars { get; private set; } = new();

    private string _pendingEvent = string.Empty;

    // --- lifecycle (called by the runtime) --------------------------------

    internal void Bind(INcHost host, NcObject self, NcGlobals? globals = null)
    {
        Host = host;
        Self = self;
        if (globals is not null)
        {
            Vars = new NcVars(globals);
        }
    }

    /// <summary>Node name of the main camera from <c>settings { main_cam(...) }</c>.</summary>
    public string MainCamera { get; protected set; } = string.Empty;

    /// <summary>Object this script is attached to, from <c>settings { link(...) }</c>.</summary>
    public string LinkedObject { get; protected set; } = string.Empty;

    protected void SetPrivate(string name, NcValue value) => Vars.SetPrivate(name, value);
    protected void SetPublic(string name, NcValue value) => Vars.SetPublic(name, value);
    protected NcValue Private(string name) => Vars.Private(name);
    protected NcValue Public(string name) => Vars.Public(name);

    protected Vector3 MouseDelta()
        => new(Host.MouseDeltaX, Host.MouseDeltaY, 0);

    protected bool InputHeld(string keyOrButton) => Host.InputHeld(keyOrButton);
    protected bool InputPressed(string keyOrButton) => Host.InputPressed(keyOrButton);
    protected bool InputReleased(string keyOrButton) => Host.InputReleased(keyOrButton);

    /// <summary>Grab / release the mouse for look-around scripts.</summary>
    protected void InputStartGrab() => Host.GrabMouse(true);
    protected void InputStopGrab() => Host.GrabMouse(false);

    internal void Awake() => OnNcAwake();

    internal void Start() => OnNcStart();
    internal void Stop() => OnNcStop();
    internal void Update() => OnNcUpdate();
    internal void Tick() => OnNcTick();
    internal void Enable() => OnNcEnable();
    internal void Disable() => OnNcDisable();

    internal void Collision(string tagName) => OnNcCollision(tagName);
    internal void TriggerEnter(string tagName) => OnNcTrigger(tagName);
    internal void TriggerExit(string tagName) => OnNcExit(tagName);

    internal void Msg(string name) => OnNcMsg(name);
    internal void Fortime() => OnNcFortime();

    protected virtual void OnNcAwake() { }
    protected virtual void OnNcStart() { }
    protected virtual void OnNcStop() { }
    protected virtual void OnNcUpdate() { }
    protected virtual void OnNcTick() { }
    protected virtual void OnNcEnable() { }
    protected virtual void OnNcDisable() { }
    protected virtual void OnNcCollision(string tagName) { }
    protected virtual void OnNcTrigger(string tagName) { }
    protected virtual void OnNcExit(string tagName) { }
    protected virtual void OnNcMsg(string name) { }
    protected virtual void OnNcFortime() { }

    // --- actions available to generated code ------------------------------

    protected void Console(string message) => Host.Console(message);

    /// <summary>
    /// <c>transform(static.out, pos(0, 1, 0))</c>.
    /// The first argument is a mode/space pair, the rest are transform ops.
    /// </summary>
    protected void Transform(TransformMode mode, CoordSpace space, params TransformOp[] ops)
        => Host.Transform(Self, new TransformRequest(mode, space, ops));

    protected void Move(Direction direction, float speed) => Host.Move(Self, direction, speed);

    protected void Jump(float force) => Host.Jump(Self, force);

    /// <summary>Main camera rotation: <c>main_cam(look(obj))</c>.</summary>
    protected void MainCam(Vector3 direction) => Host.MoveCam(direction);

    protected Vector3 Look(NcObject target) => Host.Look(target);

    /// <summary><c>look(door)</c> with a bare name resolves through the scene.</summary>
    protected Vector3 Look(string objectName) => Host.Look(Obj(objectName));

    protected NcObject? Spawn(string prefab, float x, float y, float z)
        => Host.Spawn(prefab, x, y, z);

    protected NcObject? Spawn(string prefab, Vector3 position)
        => Host.Spawn(prefab, position.X, position.Y, position.Z);

    protected void Destroy(NcObject target) => Host.Destroy(target);

    protected void SetActive(NcObject target, bool active) => Host.SetActive(target, active);

    protected void Highlight(NcObject target) => Host.Highlight(target);

    protected void Msg_Out(string name) => Host.SendMessage(name);

    protected void Wait(float seconds) => Host.Wait(seconds);

    protected bool Exists(NcObject target) => Host.Exists(target);

    protected IReadOnlyList<NcObject> Query(Tag tagValue) => Host.Query(tagValue.Name);

    /// <summary>Resolve a bare name to a scene object.</summary>
    protected NcObject Obj(string name) => Host.Find(name);

    protected bool Chance(float probability) => Random.Shared.NextDouble() < probability;

    protected float Rand(float min, float max)
        => min + (float)Random.Shared.NextDouble() * (max - min);

    protected string CurrentEvent => _pendingEvent;

    /// <summary>
    /// Namespaces: <c>anim.play(...)</c>, <c>sound.play(...)</c>.
    /// They are plain properties so nc can write a dotted call without a special
    /// case in the generator.
    /// </summary>
    protected AnimNamespace anim => new(this);
    protected SoundNamespace sound => new(this);
    protected TimeNamespace time => new(this);

    protected sealed class AnimNamespace
    {
        private readonly NcBehaviour _owner;
        public AnimNamespace(NcBehaviour owner) => _owner = owner;

        public void play(string clip) => _owner.Host.AnimPlay(_owner.Self, clip);
        public void stop(string clip) => _owner.Host.AnimStop(_owner.Self, clip);
    }

    protected sealed class SoundNamespace
    {
        private readonly NcBehaviour _owner;
        public SoundNamespace(NcBehaviour owner) => _owner = owner;

        public void play(string sound) => _owner.Host.SoundPlay(_owner.Self, sound);
        public void stop(string sound) => _owner.Host.SoundStop(_owner.Self, sound);
    }

    protected sealed class TimeNamespace
    {
        private readonly NcBehaviour _owner;
        public TimeNamespace(NcBehaviour owner) => _owner = owner;

        public float delta => _owner.Host.DeltaTime;
        public float now => _owner.Host.Time;
    }
}

/// <summary>Host used before binding and in unit tests.</summary>
internal sealed class NullNcHost : INcHost
{
    public float DeltaTime => 0f;
    public float Time => 0f;
    public float MouseDeltaX => 0f;
    public float MouseDeltaY => 0f;

    public void Console(string message) => System.Diagnostics.Debug.WriteLine($"[nc] {message}");
    public void Transform(NcObject self, TransformRequest request) { }
    public void Move(NcObject self, Direction direction, float speed) { }
    public void Jump(NcObject self, float force) { }
    public Vector3 Look(NcObject target) => Vector3.Zero;
    public void MoveCam(Vector3 direction) { }
    public NcObject? Spawn(string prefab, float x, float y, float z) => null;
    public void Destroy(NcObject target) { }
    public void SetActive(NcObject target, bool active) { }
    public void AnimPlay(NcObject self, string clip) { }
    public void AnimStop(NcObject self, string clip) { }
    public void SoundPlay(NcObject self, string sound) { }
    public void SoundStop(NcObject self, string sound) { }
    public void Highlight(NcObject target) { }
    public void SendMessage(string name) { }
    public void Wait(float seconds) { }
    public IReadOnlyList<NcObject> Query(string tagName) => Array.Empty<NcObject>();
    public NcObject Find(string name) => new(0);
    public bool Exists(NcObject target) => false;
    public bool Touching(NcObject self, string tagName) => false;
    public bool InputHeld(string keyOrButton) => false;
    public bool InputPressed(string keyOrButton) => false;
    public bool InputReleased(string keyOrButton) => false;
    public void GrabMouse(bool grabbed) { }
}
