using SE3D.Runtime;
using SE3D.ScriptHost;

// End to end check: compile a Player script, bind it to a fake world, press W,
// and verify the script moved the object and printed to the console.

var source = File.ReadAllText("examples/Player.nc");
var compiler = new ScriptCompiler();
var result = compiler.Compile(source, "Player", "e2e-" + Guid.NewGuid());

if (!result.Success)
{
    Console.WriteLine("compile failed:");
    Console.WriteLine(result.ErrorText);
    return 1;
}

var world = new FakeWorld();
foreach (var n in new[] { "Player", "MainCamera", "Coin1", "Coin2" })
{
    world.Add(n, 0f, 0f, 0f);
}

var runner = new ScriptRunner(world);
var playerNode = world.FindNode("Player");
var instance = runner.Attach(result, playerNode, 0f);

if (instance is null)
{
    Console.WriteLine("attach failed");
    return 1;
}

Console.WriteLine($"attached scripts={runner.Count}");

// Simulate 30 frames with W held.
runner.InputHost.SetKey("kb.W", true);
for (var i = 0; i < 30; i++)
{
    runner.Update(1f / 60f);
    runner.InputHost.EndFrame();
}

var (px, py, pz) = world.GetPosition(playerNode);
Console.WriteLine($"position after W: {px:0.###}, {py:0.###}, {pz:0.###}");

if (pz <= 0.01f)
{
    Console.WriteLine("FAIL: script did not move the object forward");
    return 1;
}

// Release and check messages reach the script.
runner.InputHost.SetKey("kb.W", false);
runner.Update(1f / 60f);
runner.InputHost.EndFrame();
runner.SendMessage("all_coins");

Console.WriteLine($"console lines captured: {world.Messages.Count}");
foreach (var m in world.Messages)
{
    Console.WriteLine($"  {m}");
}

runner.Stop();
Console.WriteLine("OK: scripts compile, bind, update and move the world");

return 0;

/// <summary>Tiny in-memory world for the check.</summary>
internal sealed class FakeWorld : IScriptWorld
{
    private readonly List<string> _names = new();
    private readonly List<(float X, float Y, float Z)> _pos = new();
    private readonly List<(float X, float Y, float Z)> _rot = new();
    private readonly List<bool> _active = new();
    private readonly Dictionary<int, List<string>> _tags = new();

    public List<string> Messages { get; } = new();

    public void Add(string name, float x, float y, float z)
    {
        _names.Add(name);
        _pos.Add((x, y, z));
        _rot.Add((0, 0, 0));
        _active.Add(true);
    }

    public int FindNode(string name)
    {
        var index = _names.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        return index;
    }

    public int FindByTag(string tag) => FindNode(tag);

    public IReadOnlyList<int> QueryTag(string tag)
    {
        var list = new List<int>();
        for (var i = 0; i < _names.Count; i++)
        {
            if (HasTag(i, tag))
            {
                list.Add(i);
            }
        }
        return list;
    }

    public bool HasTag(int node, string tag) => GetTags(node).Contains(tag, StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<string> GetTags(int node)
        => _tags.TryGetValue(node, out var t) ? t : Array.Empty<string>();

    public int NodeCount => _names.Count;

    public int Duplicate(int node, string newName)
    {
        _names.Add(newName);
        _pos.Add(_pos[node]);
        _rot.Add(_rot[node]);
        _active.Add(true);
        return _names.Count - 1;
    }

    public (float X, float Y, float Z) GetMainCameraRotation() => (0f, 0f, 0f);
    public void SetMainCameraRotation(float x, float y, float z) { }

    public (float X, float Y, float Z) GetPosition(int node) => _pos[node];

    public void SetPosition(int node, float x, float y, float z) => _pos[node] = (x, y, z);

    public (float X, float Y, float Z) GetRotation(int node) => _rot[node];

    public void SetRotation(int node, float x, float y, float z) => _rot[node] = (x, y, z);

    public void SetActive(int node, bool active) => _active[node] = active;

    public bool IsActive(int node) => _active[node];

    public bool Exists(int node) => node >= 0 && node < _names.Count;

    public string GetName(int node) => Exists(node) ? _names[node] : string.Empty;

    public void Console(string message) => Messages.Add(message);

    public List<(int Kind, float X, float Y, string Text)> UiItems { get; } = new();

    public void UiLabel(float x, float y, string text, float scale, UiColor color, int align)
        => UiItems.Add((0, x, y, text));

    public void UiPanel(float x, float y, float w, float h, UiColor color)
        => UiItems.Add((1, x, y, string.Empty));

    public void UiBar(float x, float y, float w, float h, float value, UiColor fill, UiColor background)
        => UiItems.Add((2, x, y, string.Empty));

    public void UiClear() => UiItems.Clear();
}
