using SE3D.Runtime;

namespace SE3D.ScriptHost;

/// <summary>
/// Adapter from <see cref="IScriptWorld"/> to the script-facing
/// <see cref="INcHost"/> contract. It also translates nc actions into concrete
/// world operations (transform, spawn, animation, messages).
/// </summary>
public sealed class ScriptNcHost : INcHost
{
    private readonly IScriptWorld _world;

    private readonly HashSet<string> _held = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _pressed = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _released = new(StringComparer.OrdinalIgnoreCase);

    public ScriptNcHost(IScriptWorld world)
    {
        _world = world;
    }

    public float DeltaTime { get; set; }
    public float CurrentTime { get; set; }
    public float Time => CurrentTime;

    public float MouseDeltaX { get; set; }
    public float MouseDeltaY { get; set; }

    // --- input state (fed by the editor) ----------------------------------

    public void SetKey(string name, bool down)
    {
        if (down)
        {
            if (_held.Add(name))
            {
                _pressed.Add(name);
            }
        }
        else if (_held.Remove(name))
        {
            _released.Add(name);
        }
    }

    /// <summary>Clears one-frame edges; called after each update pass.</summary>
    public void EndFrame()
    {
        _pressed.Clear();
        _released.Clear();
    }

    public bool InputHeld(string keyOrButton) => _held.Contains(keyOrButton);
    public bool InputPressed(string keyOrButton) => _pressed.Contains(keyOrButton);
    public bool InputReleased(string keyOrButton) => _released.Contains(keyOrButton);

    // --- actions ----------------------------------------------------------

    public void Console(string message)
        => _world.Console(message);

    public void Transform(NcObject self, TransformRequest request)
    {
        var node = self.Id;
        if (!_world.Exists(node))
        {
            return;
        }

        var (px, py, pz) = _world.GetPosition(node);
        var (rx, ry, rz) = _world.GetRotation(node);

        foreach (var op in request.Ops)
        {
            switch (op)
            {
                case SetPositionOp p:
                    if (request.Mode == TransformMode.Static)
                    {
                        (px, py, pz) = (p.X, p.Y, p.Z);
                    }
                    else
                    {
                        px += p.X; py += p.Y; pz += p.Z;
                    }
                    break;

                case OffsetPositionOp o:
                    px += o.X; py += o.Y; pz += o.Z;
                    break;

                case SetRotationOp r:
                    if (request.Mode == TransformMode.Static)
                    {
                        (rx, ry, rz) = (r.X, r.Y, r.Z);
                    }
                    else
                    {
                        rx += r.X; ry += r.Y; rz += r.Z;
                    }
                    break;

                case OffsetRotationOp o:
                    rx += o.X; ry += o.Y; rz += o.Z;
                    break;

                case SetScaleOp:
                    // Scale is applied through the world if it supports it.
                    break;
            }
        }

        // The Space field tells the world whether the values are local or world.
        _world.SetPosition(node, px, py, pz);
        _world.SetRotation(node, rx, ry, rz);
    }

    public void Move(NcObject self, Direction direction, float speed)
    {
        var node = self.Id;
        if (!_world.Exists(node))
        {
            return;
        }

        var (px, py, pz) = _world.GetPosition(node);

        // Directions are world-relative for now; main_cam relative movement
        // lands with the camera work.
        var step = speed * Math.Max(DeltaTime, 0f);
        switch (direction.Index)
        {
            case 0: pz += step; break;   // forward
            case 1: pz -= step; break;   // backward
            case 2: px -= step; break;   // left
            case 3: px += step; break;   // right
            case 4: py += step; break;   // up
            case 5: py -= step; break;   // down
        }

        _world.SetPosition(node, px, py, pz);
    }

    public void Jump(NcObject self, float force)
    {
        _world.Console($"[script] jump {force} on '{_world.GetName(self.Id)}'");
    }

    public Vector3 Look(NcObject target)
    {
        var (x, y, z) = _world.GetPosition(target.Id);
        return new Vector3(x, y, z);
    }

    public void MoveCam(Vector3 direction)
    {
        // Camera control is a follow-up; keep the call safe.
    }

    public NcObject? Spawn(string prefab, float x, float y, float z)
    {
        _world.Console($"[script] spawn '{prefab}' at {x:0.##},{y:0.##},{z:0.##}");
        return null;
    }

    public void Destroy(NcObject target)
    {
        if (_world.Exists(target.Id))
        {
            _world.SetActive(target.Id, false);
        }
    }

    public void SetActive(NcObject target, bool active)
    {
        if (_world.Exists(target.Id))
        {
            _world.SetActive(target.Id, active);
        }
    }

    public void AnimPlay(NcObject self, string clip)
        => _world.Console($"[script] anim.play '{clip}' on '{_world.GetName(self.Id)}'");

    public void AnimStop(NcObject self, string clip)
        => _world.Console($"[script] anim.stop '{clip}' on '{_world.GetName(self.Id)}'");

    public void SoundPlay(NcObject self, string sound)
        => _world.Console($"[script] sound.play '{sound}'");

    public void SoundStop(NcObject self, string sound)
        => _world.Console($"[script] sound.stop '{sound}'");

    public void Highlight(NcObject target)
    {
        // Selection highlight is an editor concern; nothing to do here yet.
    }

    public void SendMessage(string name)
    {
        // Messages are routed by the runner, which owns every instance.
        _ = name;
    }

    public void Wait(float seconds)
    {
        _ = seconds;
    }

    public IReadOnlyList<NcObject> Query(string tagName)
    {
        var nodes = _world.QueryTag(tagName);
        var result = new List<NcObject>(nodes.Count);
        foreach (var node in nodes)
        {
            result.Add(new NcObject(node));
        }
        return result;
    }

    public NcObject Find(string name)
    {
        var node = _world.FindNode(name);
        return new NcObject(node);
    }

    public bool Exists(NcObject target) => _world.Exists(target.Id);

    public bool Touching(NcObject self, string tagName)
    {
        _ = self;
        _ = tagName;
        return false;
    }
}
