using SE3D.Runtime;

namespace SE3D.ScriptHost;

/// <summary>
/// Runs compiled nc scripts against a world.
///
/// One <see cref="NcBehaviour"/> instance per attached node. The host owns the
/// lifecycle: create on start, call update every frame, dispose on stop.
/// </summary>
public sealed class ScriptRunner
{
    private readonly IScriptWorld _world;
    private readonly List<ScriptInstance> _instances = new();
    private readonly NcGlobals _globals = new();
    private readonly ScriptNcHost _host;

    public ScriptRunner(IScriptWorld world)
    {
        _world = world;
        _host = new ScriptNcHost(world);
    }

    public IReadOnlyList<ScriptInstance> Instances => _instances;

    public int Count => _instances.Count;

    /// <summary>Input sink, so the editor can forward key state.</summary>
    public ScriptNcHost InputHost => _host;

    /// <summary>Raised when a script spawns or destroys a node, for UI refresh.</summary>
    public event Action? WorldChanged;

    /// <summary>
    /// Attaches a compiled script to a node and runs <c>on_start</c>.
    /// Returns null when the class does not derive from NcBehaviour.
    /// </summary>
    public ScriptInstance? Attach(ScriptCompileResult compiled, int nodeIndex, float time)
    {
        if (!compiled.Success || compiled.Assembly is null)
        {
            return null;
        }

        var type = compiled.Assembly.GetType(compiled.ClassName);
        if (type is null || !typeof(NcBehaviour).IsAssignableFrom(type))
        {
            return null;
        }

        if (Activator.CreateInstance(type) is not NcBehaviour behaviour)
        {
            return null;
        }

        var instance = new ScriptInstance(behaviour, nodeIndex);
        _instances.Add(instance);

        // Bind is internal to the runtime assembly, so the host must live there.
        RuntimeBridge.Bind(behaviour, _host, new NcObject(nodeIndex), _globals);
        RuntimeBridge.Awake(behaviour);
        RuntimeBridge.Start(behaviour);

        instance.Started = true;
        instance.Elapsed = 0f;
        _ = time;

        return instance;
    }

    /// <summary>Runs every script's per-frame and per-tick callbacks.</summary>
    public void Update(float deltaTime)
    {
        if (deltaTime < 0f)
        {
            deltaTime = 0f;
        }

        _host.DeltaTime = deltaTime;
        _host.CurrentTime += deltaTime;

        foreach (var instance in _instances)
        {
            instance.Elapsed += deltaTime;

            RuntimeBridge.Update(instance.Behaviour);

            // on_tick follows the action rate from settings; default 60 Hz.
            var rate = instance.ActionRate > 0f ? instance.ActionRate : 60f;
            var interval = 1f / rate;
            instance.TickAccumulator += deltaTime;
            while (instance.TickAccumulator >= interval)
            {
                instance.TickAccumulator -= interval;
                RuntimeBridge.Tick(instance.Behaviour);
            }

            // fortime handlers, when a period was declared.
            if (instance.FortuneSeconds > 0f)
            {
                instance.FortuneAccumulator += deltaTime;
                if (instance.FortuneAccumulator >= instance.FortuneSeconds)
                {
                    instance.FortuneAccumulator -= instance.FortuneSeconds;
                    RuntimeBridge.Fortime(instance.Behaviour);
                }
            }
        }

        // Contact events after movement so positions are current.
        DetectContacts();

        // Clear one-frame edges so click / release fire exactly once.
        _host.EndFrame();
    }

    /// <summary>Stops every script: on_stop, then release.</summary>
    public void Stop()
    {
        foreach (var instance in _instances)
        {
            try
            {
                RuntimeBridge.Stop(instance.Behaviour);
            }
            catch (Exception ex)
            {
                _world.Console($"[script] on_stop failed: {ex.Message}");
            }
        }

        _instances.Clear();
    }

    /// <summary>Delivers a message to every script.</summary>
    public void SendMessage(string name)
    {
        foreach (var instance in _instances)
        {
            RuntimeBridge.Msg(instance.Behaviour, name);
        }
    }

    public void SendCollision(int nodeIndex, string tagName)
    {
        foreach (var instance in _instances)
        {
            if (instance.NodeIndex == nodeIndex)
            {
                RuntimeBridge.Collision(instance.Behaviour, tagName);
            }
        }
    }

    /// <summary>
    /// Detects proximity contacts between scripted nodes and tagged objects,
    /// then fires on_collision / on_trigger / on_exit handlers.
    /// Simple AABB proximity, replaced by the physics solver later.
    /// </summary>
    public void DetectContacts()
    {
        if (_instances.Count == 0)
        {
            return;
        }

        const float radius = 1.0f;

        foreach (var instance in _instances)
        {
            var node = instance.NodeIndex;
            if (!_world.Exists(node))
            {
                continue;
            }

            var (sx, sy, sz) = _world.GetPosition(node);

            // Collect every tag currently in range.
            var inRange = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var other in _allNodes())
            {
                if (other == node || !_world.Exists(other) || !_world.IsActive(other))
                {
                    continue;
                }

                var (ox, oy, oz) = _world.GetPosition(other);
                if (MathF.Abs(ox - sx) > radius ||
                    MathF.Abs(oy - sy) > radius ||
                    MathF.Abs(oz - sz) > radius)
                {
                    continue;
                }

                foreach (var tag in _world.GetTags(other))
                {
                    inRange.Add(tag);
                }
            }

            var previous = instance.Contacts;

            // New contacts: collision and trigger.
            foreach (var tag in inRange)
            {
                if (!previous.Contains(tag))
                {
                    RuntimeBridge.Collision(instance.Behaviour, tag);
                    RuntimeBridge.Trigger(instance.Behaviour, tag);
                }
            }

            // Lost contacts: exit.
            foreach (var tag in previous)
            {
                if (!inRange.Contains(tag))
                {
                    RuntimeBridge.Exit(instance.Behaviour, tag);
                }
            }

            instance.Contacts.Clear();
            foreach (var tag in inRange)
            {
                instance.Contacts.Add(tag);
            }
        }
    }

    /// <summary>Node indices to check for contacts.</summary>
    private IEnumerable<int> _allNodes()
    {
        for (var i = 0; i < _world.NodeCount; i++)
        {
            yield return i;
        }
    }
}

/// <summary>One live script bound to a node.</summary>
public sealed class ScriptInstance
{
    public ScriptInstance(NcBehaviour behaviour, int nodeIndex)
    {
        Behaviour = behaviour;
        NodeIndex = nodeIndex;
    }

    public NcBehaviour Behaviour { get; }
    public int NodeIndex { get; }
    public bool Started { get; set; }
    public float Elapsed { get; set; }
    public float TickAccumulator { get; set; }
    public float FortuneAccumulator { get; set; }

    /// <summary>Read from the script's settings: <c>action_rate</c>.</summary>
    public float ActionRate { get; set; } = 60f;

    /// <summary>Read from the script's <c>fortime(n)</c> declaration.</summary>
    public float FortuneSeconds { get; set; }

    /// <summary>Tags currently touching this node, for enter/exit detection.</summary>
    public HashSet<string> Contacts { get; } = new(StringComparer.OrdinalIgnoreCase);
}
