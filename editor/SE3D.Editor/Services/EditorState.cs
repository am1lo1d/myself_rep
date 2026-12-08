using System.Collections.ObjectModel;
using SE3D.Editor.Models;

namespace SE3D.Editor.Services;

/// <summary>
/// Editor-side scene state.
///
/// The native core owns the scene graph; this class mirrors it into observable
/// nodes for the UI. Two rules keep the mirror honest:
///   * native -> UI happens on load / add (cheap, rare);
///   * UI -> native happens through the node setters (transform, name, active).
///
/// When the native scene is unavailable (se3d.dll missing) the mirror simply
/// behaves as a standalone in-memory scene, so the UI still works.
/// </summary>
public sealed class EditorState
{
    public static EditorState Current { get; } = new();

    public ObservableCollection<SceneNode> SceneRoot { get; } = new();

    public SceneNode? SelectedNode { get; private set; }

    public string ProjectName { get; set; } = "SampleScene";

    public string ProjectPath { get; set; } = string.Empty;

    public string ScenePath { get; set; } = string.Empty;

    public bool IsDirty { get; private set; }

    public event Action<SceneNode?>? SelectionChanged;
    public event Action? SceneChanged;

    private EditorState()
    {
        if (!NativeScene.Initialize())
        {
            LogService.Warn("EditorState: native scene unavailable, running in-memory");
        }

        BuildDefaultScene();
    }

    // --- scene building ---------------------------------------------------

    private void BuildDefaultScene()
    {
        SceneRoot.Clear();
        NativeScene.Clear();

        var environment = AddRoot("Environment", SceneNodeKind.GameObject);
        var sun = AddChild(environment, "Directional Light", SceneNodeKind.Light);
        sun.Light.Type = LightType.Directional;
        sun.Light.R = 1f; sun.Light.G = 0.96f; sun.Light.B = 0.88f;
        sun.Light.Intensity = 1.1f;
        sun.RotationX = 50;
        sun.RotationY = -30;

        var camera = AddChild(environment, "Main Camera", SceneNodeKind.Camera);
        camera.PositionX = 0; camera.PositionY = 3; camera.PositionZ = -8;

        var ground = AddChild(environment, "Ground");
        ground.Mesh = MeshKind.Plane;
        ground.ScaleX = 24; ground.ScaleY = 1; ground.ScaleZ = 24;
        ground.Material.R = 0.20f; ground.Material.G = 0.22f; ground.Material.B = 0.26f;
        ground.Material.Roughness = 0.95f;

        var player = AddRoot("Player");
        AddChild(player, "PlayerController", SceneNodeKind.Script);
        var body = AddChild(player, "Body");
        body.Mesh = MeshKind.Cube;
        body.PositionY = 0;
        body.ScaleX = 1; body.ScaleY = 1.6f; body.ScaleZ = 1;
        body.Material.R = 0.35f; body.Material.G = 0.62f; body.Material.B = 0.95f;
        body.Material.Roughness = 0.35f;

        var head = AddChild(player, "Head");
        head.Mesh = MeshKind.Sphere;
        head.PositionY = 1.75f;
        head.ScaleX = 0.45f; head.ScaleY = 0.45f; head.ScaleZ = 0.45f;
        head.Material.R = 0.92f; head.Material.G = 0.78f; head.Material.B = 0.62f;
        head.Material.Roughness = 0.6f;

        var props = AddRoot("Props");
        var crate1 = AddChild(props, "Crate_01");
        crate1.Mesh = MeshKind.Cube;
        crate1.PositionX = 3;
        crate1.Material.R = 0.62f; crate1.Material.G = 0.45f; crate1.Material.B = 0.25f;
        crate1.Material.Roughness = 0.8f;

        var barrel = AddChild(props, "Barrel");
        barrel.Mesh = MeshKind.Cylinder;
        barrel.PositionX = -3.2f;
        barrel.PositionZ = 1.8f;
        barrel.ScaleX = 0.9f; barrel.ScaleY = 1.1f; barrel.ScaleZ = 0.9f;
        barrel.Material.R = 0.45f; barrel.Material.G = 0.32f; barrel.Material.B = 0.22f;
        barrel.Material.Metallic = 0.35f;
        barrel.Material.Roughness = 0.45f;

        var lamp = AddChild(props, "Point Light", SceneNodeKind.Light);
        lamp.Light.Type = LightType.Point;
        lamp.Light.R = 1f; lamp.Light.G = 0.78f; lamp.Light.B = 0.45f;
        lamp.Light.Intensity = 1.6f;
        lamp.Light.Range = 9f;
        lamp.PositionX = 4.5f;
        lamp.PositionY = 3.0f;
        lamp.PositionZ = 2.5f;

        Select(player);
        IsDirty = false;
    }

    private static void SetPosition(SceneNode node, float x, float y, float z)
    {
        node.PositionX = x;
        node.PositionY = y;
        node.PositionZ = z;
    }

    private SceneNode AddRoot(string name, SceneNodeKind kind = SceneNodeKind.GameObject)
    {
        var index = NativeScene.AddNode(-1, name, kind);
        var node = new SceneNode(name, kind) { Index = index };
        HookNativeSync(node);
        SceneRoot.Add(node);
        return node;
    }

    private SceneNode AddChild(SceneNode parent, string name, SceneNodeKind kind = SceneNodeKind.GameObject)
    {
        var index = NativeScene.AddNode(parent.Index, name, kind);
        var node = new SceneNode(name, kind) { Index = index };
        HookNativeSync(node);
        parent.Children.Add(node);
        return node;
    }

    /// <summary>Push UI-side edits into the native scene as the user types.</summary>
    private void HookNativeSync(SceneNode node)
    {
        node.PropertyChanged += (_, e) =>
        {
            if (!NativeScene.IsAvailable || node.Index < 0)
            {
                return;
            }

            switch (e.PropertyName)
            {
                case nameof(SceneNode.Name):
                    NativeScene.SetName(node.Index, node.Name);
                    IsDirty = true;
                    break;

                case nameof(SceneNode.IsActive):
                    NativeScene.SetActive(node.Index, node.IsActive);
                    IsDirty = true;
                    break;

                case nameof(SceneNode.PositionX):
                case nameof(SceneNode.PositionY):
                case nameof(SceneNode.PositionZ):
                case nameof(SceneNode.RotationX):
                case nameof(SceneNode.RotationY):
                case nameof(SceneNode.RotationZ):
                case nameof(SceneNode.ScaleX):
                case nameof(SceneNode.ScaleY):
                case nameof(SceneNode.ScaleZ):
                    PushTransform(node);
                    break;
            }
        };

        node.MeshChanged += (_, mesh) =>
        {
            if (NativeScene.IsAvailable && node.Index >= 0)
            {
                NativeScene.SetMesh(node.Index, (int)mesh);
                IsDirty = true;
            }
        };

        node.Material.PropertyChanged += (_, _) => PushMaterial(node);
        node.Light.PropertyChanged += (_, _) => PushLight(node);
        node.Collider.PropertyChanged += (_, _) => PushCollider(node);

        node.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SceneNode.ScriptPath) &&
                NativeScene.IsAvailable && node.Index >= 0)
            {
                NativeScene.SetScript(node.Index, node.ScriptPath);
                IsDirty = true;
            }

            if (e.PropertyName == nameof(SceneNode.Tags) &&
                NativeScene.IsAvailable && node.Index >= 0)
            {
                NativeScene.SetTags(node.Index, node.Tags);
                IsDirty = true;
            }
        };
    }

    private void PushTransform(SceneNode node)
    {
        if (!NativeScene.IsAvailable || node.Index < 0)
        {
            return;
        }

        NativeScene.SetTransform(node.Index, node.ToNativeTransform());
        IsDirty = true;
    }

    private void PushMaterial(SceneNode node)
    {
        if (!NativeScene.IsAvailable || node.Index < 0)
        {
            return;
        }

        var m = node.Material;
        NativeScene.SetMaterial(node.Index, new NativeScene.NativeMaterial
        {
            R = m.R, G = m.G, B = m.B,
            Metallic = m.Metallic,
            Roughness = m.Roughness,
            Emissive = m.Emissive,
            Opacity = m.Opacity,
        });
        IsDirty = true;
    }

    private void PushLight(SceneNode node)
    {
        if (!NativeScene.IsAvailable || node.Index < 0)
        {
            return;
        }

        var l = node.Light;
        NativeScene.SetLight(node.Index, new NativeScene.NativeLight
        {
            Type = (int)l.Type,
            R = l.R, G = l.G, B = l.B,
            Intensity = l.Intensity,
            Range = l.Range,
            SpotAngle = l.SpotAngle,
        });
        IsDirty = true;
    }

    private void PushCollider(SceneNode node)
    {
        if (!NativeScene.IsAvailable || node.Index < 0)
        {
            return;
        }

        var c = node.Collider;
        NativeScene.SetCollider(node.Index, new NativeScene.NativeCollider
        {
            Kind = (int)c.Kind,
            HalfX = c.HalfX,
            HalfY = c.HalfY,
            HalfZ = c.HalfZ,
            IsStatic = c.IsStatic ? 1 : 0,
            Mass = c.Mass,
        });
        IsDirty = true;
    }

    // --- selection --------------------------------------------------------

    public void Select(SceneNode? node)
    {
        if (ReferenceEquals(SelectedNode, node))
        {
            return;
        }

        if (SelectedNode is not null)
        {
            SelectedNode.IsSelected = false;
        }

        SelectedNode = node;

        if (node is not null)
        {
            node.IsSelected = true;
        }

        NativeScene.SetSelection(node?.Index ?? -1);
        SelectionChanged?.Invoke(node);
    }

    // --- persistence ------------------------------------------------------

    public bool SaveScene(string path)
    {
        if (!NativeScene.IsAvailable)
        {
            LogService.Warn("SaveScene: native scene unavailable");
            return false;
        }

        if (!NativeScene.Save(path))
        {
            return false;
        }

        ScenePath = path;
        IsDirty = false;
        LogService.Info($"Scene saved: {path}");
        return true;
    }

    public bool LoadScene(string path)
    {
        if (!NativeScene.IsAvailable)
        {
            LogService.Warn("LoadScene: native scene unavailable");
            return false;
        }

        if (!NativeScene.Load(path))
        {
            return false;
        }

        RebuildMirrorFromNative();
        ScenePath = path;
        IsDirty = false;
        LogService.Info($"Scene loaded: {path}");
        return true;
    }

    /// <summary>Recreate the observable tree from whatever the native scene holds.</summary>
    private void RebuildMirrorFromNative()
    {
        SceneRoot.Clear();
        var count = NativeScene.NodeCount;
        if (count <= 0)
        {
            return;
        }

        var byIndex = new Dictionary<int, SceneNode>();

        for (var i = 0; i < count; i++)
        {
            var name = NativeScene.GetName(i);
            var kind = (SceneNodeKind)NativeScene.GetNodeKind(i);
            var node = new SceneNode(name, kind) { Index = i, IsActive = NativeScene.GetActive(i) };
            node.ApplyNativeTransform(NativeScene.GetTransform(i));

            // Appearance is read without raising change notifications so the
            // sync handlers do not write straight back into the native scene.
            node.ApplyNativeMesh((MeshKind)NativeScene.GetMesh(i));
            node.ApplyNativeScript(NativeScene.GetScript(i));
            node.ApplyNativeTags(NativeScene.GetTags(i));

            var material = NativeScene.GetMaterial(i);
            node.Material.ApplyNative(material);

            var light = NativeScene.GetLight(i);
            node.Light.ApplyNative(light);

            node.Collider.ApplyNative(NativeScene.GetCollider(i));

            HookNativeSync(node);
            byIndex[i] = node;
        }

        // Parents are always created before children in the file, so a single
        // pass is enough to rebuild the tree.
        for (var i = 0; i < count; i++)
        {
            var parent = NativeScene.GetParent(i);
            if (parent < 0 || !byIndex.TryGetValue(parent, out var parentNode))
            {
                SceneRoot.Add(byIndex[i]);
            }
            else
            {
                parentNode.Children.Add(byIndex[i]);
            }
        }

        Select(byIndex.Count > 0 ? byIndex[0] : null);
        SceneChanged?.Invoke();
    }

    /// <summary>Marks the scene dirty (used by panels that mutate directly).</summary>
    public void MarkDirty() => IsDirty = true;

    public void ResetDirty() => IsDirty = false;
}
