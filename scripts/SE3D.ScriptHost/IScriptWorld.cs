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

    (float X, float Y, float Z) GetPosition(int node);
    void SetPosition(int node, float x, float y, float z);

    (float X, float Y, float Z) GetRotation(int node);
    void SetRotation(int node, float x, float y, float z);

    void SetActive(int node, bool active);
    bool IsActive(int node);
    bool Exists(int node);

    /// <summary>Node name for diagnostics and <c>look(name)</c>.</summary>
    string GetName(int node);

    void Console(string message);
}
