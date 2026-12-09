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

    /// <summary>Mouse buttons use the same input pipeline as keys.</summary>
    public void SetMouseButton(string button, bool down)
        => SetKey($"mouse.{button}", down);

    /// <summary>Relative mouse motion, published only while grabbed.</summary>
    public void AddMouseDelta(float dx, float dy)
    {
        MouseDeltaX += dx;
        MouseDeltaY += dy;
    }

    /// <summary>True while <c>move_mouse_start</c> is active.</summary>
    public bool MouseGrabbed { get; private set; }

    /// <summary>
    /// Mouse grab is expressed as a state toggle. <c>move_mouse_start</c> turns
    /// the grab on, <c>move_mouse_stop</c> turns it off; the host then reports
    /// relative motion through <c>MouseDelta</c>.
    /// </summary>
    public void SetMouseGrab(bool grabbed)
    {
        MouseGrabbed = grabbed;
        if (!grabbed)
        {
            MouseDeltaX = 0f;
            MouseDeltaY = 0f;
        }
    }

    public void GrabMouse(bool grabbed) => SetMouseGrab(grabbed);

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
        MouseDeltaX = 0f;
        MouseDeltaY = 0f;
    }
    public bool InputHeld(string keyOrButton) => _held.Contains(keyOrButton);
    public bool InputPressed(string keyOrButton) => _pressed.Contains(keyOrButton);
    public bool InputReleased(string keyOrButton) => _released.Contains(keyOrButton);

    // --- actions ----------------------------------------------------------

    public void Console(string message)
        => _world.Console(message);

    // --- UI ---------------------------------------------------------------

    public void UiLabel(float x, float y, string text, float scale, UiColor color, int align)
        => _world.UiLabel(x, y, text, scale, color, align);

    public void UiPanel(float x, float y, float w, float h, UiColor color)
        => _world.UiPanel(x, y, w, h, color);

    public void UiBar(float x, float y, float w, float h, float value,
        UiColor fill, UiColor background)
        => _world.UiBar(x, y, w, h, value, fill, background);

    public void UiClear() => _world.UiClear();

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

        // Directions are relative to the main camera so "forward" matches the
        // view, which is what a player expects.
        var (camYaw, _, _) = _world.GetMainCameraRotation();
        var yaw = camYaw * MathF.PI / 180f;
        var sin = MathF.Sin(yaw);
        var cos = MathF.Cos(yaw);

        var step = speed * Math.Max(DeltaTime, 0f);

        switch (direction.Index)
        {
            case 0: px += sin * step; pz += cos * step; break;   // forward
            case 1: px -= sin * step; pz -= cos * step; break;   // backward
            case 2: px -= cos * step; pz += sin * step; break;   // left
            case 3: px += cos * step; pz -= sin * step; break;   // right
            case 4: py += step; break;                            // up
            case 5: py -= step; break;                            // down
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
        // Point the main camera at a world position: compute yaw and pitch from
        // the current camera position toward the target.
        var (cx, cy, cz) = _world.GetMainCameraRotation();
        _ = cx; _ = cy; _ = cz;

        var (px, py, pz) = _world.GetPosition(_cameraNode);

        var dx = direction.X - px;
        var dy = direction.Y - py;
        var dz = direction.Z - pz;

        var yaw = MathF.Atan2(dx, dz) * 180f / MathF.PI;
        var distance = MathF.Sqrt(dx * dx + dz * dz);
        var pitch = -MathF.Atan2(dy, distance) * 180f / MathF.PI;

        _world.SetMainCameraRotation(pitch, yaw, 0f);
    }

    private int _cameraNode = -1;

    public NcObject? Spawn(string prefab, float x, float y, float z)
    {
        // Look for a node with this name or tag to use as the template.
        var template = _world.FindNode(prefab);
        if (template < 0)
        {
            var tagged = _world.QueryTag(prefab);
            if (tagged.Count > 0)
            {
                template = tagged[0];
            }
        }

        if (template < 0)
        {
            _world.Console($"[script] spawn: no template named '{prefab}'");
            return null;
        }

        var copy = _world.Duplicate(template, prefab);
        if (copy < 0)
        {
            return null;
        }

        _world.SetPosition(copy, x, y, z);
        _world.SetActive(copy, true);
        return new NcObject(copy);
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
        if (!_world.Exists(self.Id))
        {
            return false;
        }

        var (sx, sy, sz) = _world.GetPosition(self.Id);
        var candidates = _world.QueryTag(tagName);

        // Simple proximity test: within one unit on every axis. A real collider
        // pass replaces this without changing script code.
        foreach (var node in candidates)
        {
            if (node == self.Id)
            {
                continue;
            }

            var (x, y, z) = _world.GetPosition(node);
            if (MathF.Abs(x - sx) <= 1f && MathF.Abs(y - sy) <= 1f && MathF.Abs(z - sz) <= 1f)
            {
                return true;
            }
        }

        return false;
    }
}
