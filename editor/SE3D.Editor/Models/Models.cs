using System.Collections.ObjectModel;

namespace SE3D.Editor.Models;

public enum SceneNodeKind
{
    GameObject,
    Camera,
    Light,
    Script,
}

/// <summary>Built-in procedural primitives exposed by the native renderer.</summary>
public enum MeshKind
{
    None = 0,
    Cube = 1,
    Sphere = 2,
    Plane = 3,
    Cylinder = 4,
    Cone = 5,
    Torus = 6,
}

public enum LightType
{
    Directional = 0,
    Point = 1,
    Spot = 2,
}

/// <summary>Collider shapes understood by the physics solver.</summary>
public enum ColliderKind
{
    None = 0,
    Box = 1,
    Sphere = 2,
    Capsule = 3,
    Mesh = 4,
}

/// <summary>Mirror of the native <c>se3d_collider</c> struct.</summary>
public sealed class ColliderProperties : ObservableObject
{
    private ColliderKind _kind = ColliderKind.None;
    private float _halfX = 0.5f, _halfY = 0.5f, _halfZ = 0.5f;
    private bool _isStatic = true;
    private float _mass = 1f;

    public ColliderKind Kind
    {
        get => _kind;
        set => Set(ref _kind, value);
    }

    public float HalfX { get => _halfX; set => Set(ref _halfX, value); }
    public float HalfY { get => _halfY; set => Set(ref _halfY, value); }
    public float HalfZ { get => _halfZ; set => Set(ref _halfZ, value); }

    public bool IsStatic { get => _isStatic; set => Set(ref _isStatic, value); }
    public float Mass { get => _mass; set => Set(ref _mass, value); }

    public string Summary => Kind switch
    {
        ColliderKind.None => "No collider: scripts and physics ignore this object.",
        ColliderKind.Box => $"Box {_halfX * 2:0.##} x {_halfY * 2:0.##} x {_halfZ * 2:0.##}",
        ColliderKind.Sphere => $"Sphere r={_halfX:0.##}",
        ColliderKind.Capsule => $"Capsule r={_halfX:0.##}",
        _ => "Mesh bounds",
    };

    /// <summary>Silent load used when mirroring the native scene.</summary>
    public void ApplyNative(Services.NativeScene.NativeCollider c)
    {
        _kind = (ColliderKind)c.Kind;
        _halfX = c.HalfX; _halfY = c.HalfY; _halfZ = c.HalfZ;
        _isStatic = c.IsStatic != 0;
        _mass = c.Mass;
    }
}

/// <summary>Mirror of the native <c>se3d_material</c> struct.</summary>
public sealed class MaterialProperties : ObservableObject
{
    private float _r = 0.56f, _g = 0.72f, _b = 0.94f;
    private float _metallic;
    private float _roughness = 0.55f;
    private float _emissive;
    private float _opacity = 1f;

    public float R { get => _r; set => Set(ref _r, value); }
    public float G { get => _g; set => Set(ref _g, value); }
    public float B { get => _b; set => Set(ref _b, value); }
    public float Metallic { get => _metallic; set => Set(ref _metallic, value); }
    public float Roughness { get => _roughness; set => Set(ref _roughness, value); }
    public float Emissive { get => _emissive; set => Set(ref _emissive, value); }
    public float Opacity { get => _opacity; set => Set(ref _opacity, value); }

    public string HexColor
    {
        get => $"#{ToByte(_r):X2}{ToByte(_g):X2}{ToByte(_b):X2}";
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            var hex = value.TrimStart('#');
            if (hex.Length < 6 ||
                !byte.TryParse(hex[..2], System.Globalization.NumberStyles.HexNumber, null, out var r) ||
                !byte.TryParse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out var g) ||
                !byte.TryParse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
            {
                return;
            }

            R = r / 255f;
            G = g / 255f;
            B = b / 255f;
        }
    }

    private static int ToByte(float value)
        => (int)Math.Clamp(MathF.Round(value * 255f), 0, 255);

    /// <summary>Silent load used when mirroring the native scene.</summary>
    public void ApplyNative(Services.NativeScene.NativeMaterial m)
    {
        _r = m.R; _g = m.G; _b = m.B;
        _metallic = m.Metallic;
        _roughness = m.Roughness;
        _emissive = m.Emissive;
        _opacity = m.Opacity;
    }
}

public sealed class LightProperties : ObservableObject
{
    private LightType _type = LightType.Directional;
    private float _r = 1f, _g = 0.95f, _b = 0.85f;
    private float _intensity = 1f;
    private float _range = 10f;
    private float _spotAngle = 30f;

    public LightType Type { get => _type; set => Set(ref _type, value); }
    public float R { get => _r; set => Set(ref _r, value); }
    public float G { get => _g; set => Set(ref _g, value); }
    public float B { get => _b; set => Set(ref _b, value); }
    public float Intensity { get => _intensity; set => Set(ref _intensity, value); }
    public float Range { get => _range; set => Set(ref _range, value); }
    public float SpotAngle { get => _spotAngle; set => Set(ref _spotAngle, value); }

    public string HexColor
    {
        get => $"#{ToByte(_r):X2}{ToByte(_g):X2}{ToByte(_b):X2}";
        set
        {
            var hex = (value ?? string.Empty).TrimStart('#');
            if (hex.Length < 6 ||
                !byte.TryParse(hex[..2], System.Globalization.NumberStyles.HexNumber, null, out var r) ||
                !byte.TryParse(hex.Substring(2, 2), System.Globalization.NumberStyles.HexNumber, null, out var g) ||
                !byte.TryParse(hex.Substring(4, 2), System.Globalization.NumberStyles.HexNumber, null, out var b))
            {
                return;
            }

            R = r / 255f;
            G = g / 255f;
            B = b / 255f;
        }
    }

    private static int ToByte(float value)
        => (int)Math.Clamp(MathF.Round(value * 255f), 0, 255);

    /// <summary>Silent load used when mirroring the native scene.</summary>
    public void ApplyNative(Services.NativeScene.NativeLight l)
    {
        _type = (LightType)l.Type;
        _r = l.R; _g = l.G; _b = l.B;
        _intensity = l.Intensity;
        _range = l.Range;
        _spotAngle = l.SpotAngle;
    }
}

/// <summary>
/// A node of the scene hierarchy.
/// </summary>
public sealed class SceneNode : ObservableObject
{
    private string _name = "GameObject";
    private bool _isActive = true;
    private bool _isExpanded = true;
    private bool _isSelected;

    private float _positionX, _positionY, _positionZ;
    private float _rotationX, _rotationY, _rotationZ;
    private float _scaleX = 1f, _scaleY = 1f, _scaleZ = 1f;

    public SceneNode(string name = "GameObject", SceneNodeKind kind = SceneNodeKind.GameObject)
    {
        _name = name;
        Kind = kind;
    }

    /// <summary>Index in the native scene graph, or -1 when running in-memory only.</summary>
    public int Index { get; init; } = -1;

    public SceneNodeKind Kind { get; }

    private MeshKind _mesh = MeshKind.None;
    private string _scriptPath = string.Empty;
    private string _tags = string.Empty;

    /// <summary>Comma-separated tags used by collisions and for_each.</summary>
    public string Tags
    {
        get => _tags;
        set => Set(ref _tags, value ?? string.Empty);
    }

    /// <summary>Relative path of the .nc script attached to this node, or empty.</summary>
    public string ScriptPath
    {
        get => _scriptPath;
        set => Set(ref _scriptPath, value ?? string.Empty);
    }

    public bool HasScript => !string.IsNullOrWhiteSpace(_scriptPath);

    public string ScriptFileName
        => HasScript ? System.IO.Path.GetFileName(_scriptPath) : string.Empty;

    /// <summary>Procedural mesh drawn by the renderer. None = gizmo only.</summary>
    public MeshKind Mesh
    {
        get => _mesh;
        set
        {
            if (Set(ref _mesh, value))
            {
                MeshChanged?.Invoke(this, value);
            }
        }
    }

    public MaterialProperties Material { get; } = new();

    public LightProperties Light { get; } = new();

    public ColliderProperties Collider { get; } = new();

    public event Action<SceneNode, MeshKind>? MeshChanged;

    public string Name
    {
        get => _name;
        set => Set(ref _name, value);
    }

    public bool IsActive
    {
        get => _isActive;
        set => Set(ref _isActive, value);
    }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => Set(ref _isExpanded, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => Set(ref _isSelected, value);
    }

    public ObservableCollection<SceneNode> Children { get; } = new();

    public SceneNode Add(SceneNode child)
    {
        Children.Add(child);
        return child;
    }

    // Inspector-editable transform. Every setter goes through Set() so the
    // editor can mirror the change into the native scene graph.
    public float PositionX { get => _positionX; set => Set(ref _positionX, value); }
    public float PositionY { get => _positionY; set => Set(ref _positionY, value); }
    public float PositionZ { get => _positionZ; set => Set(ref _positionZ, value); }

    public float RotationX { get => _rotationX; set => Set(ref _rotationX, value); }
    public float RotationY { get => _rotationY; set => Set(ref _rotationY, value); }
    public float RotationZ { get => _rotationZ; set => Set(ref _rotationZ, value); }

    public float ScaleX { get => _scaleX; set => Set(ref _scaleX, value); }
    public float ScaleY { get => _scaleY; set => Set(ref _scaleY, value); }
    public float ScaleZ { get => _scaleZ; set => Set(ref _scaleZ, value); }

    public Services.NativeScene.Transform ToNativeTransform() => new()
    {
        Px = PositionX, Py = PositionY, Pz = PositionZ,
        Rx = RotationX, Ry = RotationY, Rz = RotationZ,
        Sx = ScaleX, Sy = ScaleY, Sz = ScaleZ,
    };

    public void ApplyNativeTransform(Services.NativeScene.Transform t)
    {
        _positionX = t.Px; _positionY = t.Py; _positionZ = t.Pz;
        _rotationX = t.Rx; _rotationY = t.Ry; _rotationZ = t.Rz;
        _scaleX = t.Sx; _scaleY = t.Sy; _scaleZ = t.Sz;
    }

    /// <summary>Sets the mesh without notifying (used when loading a scene).</summary>
    public void ApplyNativeMesh(MeshKind mesh) => _mesh = mesh;

    /// <summary>Sets the script path without notifying (used when loading a scene).</summary>
    public void ApplyNativeScript(string path) => _scriptPath = path ?? string.Empty;

    /// <summary>Sets tags without notifying (used when loading a scene).</summary>
    public void ApplyNativeTags(string tags) => _tags = tags ?? string.Empty;

    /// <summary>
    /// Updates the position silently, without raising change notifications.
    /// Play mode uses this to mirror native transforms every frame; raising
    /// notifications would feed values straight back into the native scene.
    /// </summary>
    public void ApplySilentTransform(float x, float y, float z,
        float rx, float ry, float rz)
    {
        _positionX = x; _positionY = y; _positionZ = z;
        _rotationX = rx; _rotationY = ry; _rotationZ = rz;
    }
}

public enum LogLevel
{
    Trace,
    Info,
    Warn,
    Error,
}

public sealed class LogEntry
{
    public LogEntry(LogLevel level, string message)
    {
        Level = level;
        Message = message;
        Time = DateTime.Now;
    }

    public LogLevel Level { get; }
    public string Message { get; }
    public DateTime Time { get; }

    public string TimeText => Time.ToString("HH:mm:ss");

    public string LevelText => Level switch
    {
        LogLevel.Trace => "trace",
        LogLevel.Info => "info",
        LogLevel.Warn => "warn",
        _ => "error",
    };

    public System.Windows.Media.Brush LevelBrush => Level switch
    {
        LogLevel.Trace => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6B, 0x72, 0x7C)),
        LogLevel.Info => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x4C, 0x9A, 0xFF)),
        LogLevel.Warn => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xD8, 0xA6, 0x57)),
        _ => new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0xE0, 0x52, 0x52)),
    };
}
