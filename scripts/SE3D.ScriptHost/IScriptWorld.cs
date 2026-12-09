using SE3D.Runtime;

namespace SE3D.ScriptHost;

/// <summary>
/// Minimal game world the script host talks to.
///
/// The editor provides an implementation backed by the native scene; the
/// standalone game runtime will provide another. Keeping this interface narrow
/// means scripts can run in both without changes.
/// </summary>
public interface IScriptWorld
{
    /// <summary>Resolve a node index by object name, or -1.</summary>
    int FindNode(string name);

    /// <summary>Resolve a node index by tag, or -1.</summary>
    int FindByTag(string tag);

    /// <summary>All node indices carrying a tag.</summary>
    IReadOnlyList<int> QueryTag(string tag);

    /// <summary>True when the node carries the tag.</summary>
    bool HasTag(int node, string tag);

    /// <summary>Every tag on a node.</summary>
    IReadOnlyList<string> GetTags(int node);

    /// <summary>Total node count, used for contact checks.</summary>
    int NodeCount { get; }

    /// <summary>Duplicates a node (with children) and returns the new index, or -1.</summary>
    int Duplicate(int node, string newName);

    (float X, float Y, float Z) GetPosition(int node);
    void SetPosition(int node, float x, float y, float z);

    (float X, float Y, float Z) GetRotation(int node);
    void SetRotation(int node, float x, float y, float z);

    /// <summary>Rotation of a node the camera should follow, used by main_cam.</summary>
    (float X, float Y, float Z) GetMainCameraRotation();
    void SetMainCameraRotation(float x, float y, float z);

    void SetActive(int node, bool active);
    bool IsActive(int node);
    bool Exists(int node);

    /// <summary>Node name for diagnostics and <c>look(name)</c>.</summary>
    string GetName(int node);

    void Console(string message);

    // UI: scripts describe widgets, the host forwards them to the renderer.
    void UiLabel(float x, float y, string text, float scale, UiColor color, int align);
    void UiPanel(float x, float y, float w, float h, UiColor color);
    void UiBar(float x, float y, float w, float h, float value, UiColor fill, UiColor background);
    void UiClear();
}
