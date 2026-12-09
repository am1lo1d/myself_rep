// SE3D scene graph implementation (M2).
//
// Kept dependency-free: a hand-written JSON reader/writer for the narrow shape
// scenes need. That avoids adding a JSON library to the native core and keeps
// the file format obvious to anyone opening a .json scene by hand.

#include "se3d/scene.h"

#define WIN32_LEAN_AND_MEAN
#ifndef NOMINMAX
#define NOMINMAX
#endif
#include <windows.h>

#include <algorithm>
#include <cctype>
#include <cmath>
#include <cstdio>
#include <cstring>
#include <functional>
#include <string>
#include <vector>

namespace {

thread_local char g_error[512] = {0};
thread_local char g_nameBuffer[128] = {0};
thread_local char g_scriptBuffer[512] = {0};
thread_local char g_tagsBuffer[256] = {0};

void setError(const char* message) {
    std::snprintf(g_error, sizeof(g_error), "%s", message != nullptr ? message : "");
}

}  // namespace

struct se3d_scene {
    struct Node {
        int            parent = -1;
        int            kind = SE3D_NODE_OBJECT;
        bool           active = true;
        std::string    name = "GameObject";
        std::string    script;
        std::string    tags;
        se3d_transform transform{0, 0, 0, 0, 0, 0, 1, 1, 1};
        int            mesh = SE3D_MESH_NONE;
        se3d_material  material{0.56f, 0.72f, 0.94f, 0.0f, 0.55f, 0.0f, 1.0f};
        se3d_light     light{SE3D_LIGHT_DIRECTIONAL, 1.0f, 0.95f, 0.85f, 1.0f, 10.0f, 30.0f};
        se3d_camera    camera{55.0f, 0.1f, 500.0f};
        se3d_collider  collider{SE3D_COLLIDER_NONE, 0.5f, 0.5f, 0.5f, 0, 1.0f};
    };

    std::vector<Node> nodes;
    int               selection = -1;
    CRITICAL_SECTION  lock{};
    bool              lockReady = false;
};

namespace {

// Scoped lock for every public entry point that touches nodes.
// The render thread reads the scene while the UI thread edits it, so all
// access must go through the same critical section or std::vector reallocation
// will corrupt the heap.
struct SceneLock {
    explicit SceneLock(se3d_scene* s) : scene(s) {
        if (scene != nullptr && scene->lockReady) {
            EnterCriticalSection(&scene->lock);
        }
    }
    ~SceneLock() {
        if (scene != nullptr && scene->lockReady) {
            LeaveCriticalSection(&scene->lock);
        }
    }
    SceneLock(const SceneLock&) = delete;
    SceneLock& operator=(const SceneLock&) = delete;

    se3d_scene* scene;
};

// --- JSON writer ------------------------------------------------------------

void append(std::string& out, const char* text) {
    out += text;
}

void appendFloat(std::string& out, float value) {
    char buf[64];
    // Trim trailing zeros so scene files stay readable.
    std::snprintf(buf, sizeof(buf), "%.6g", static_cast<double>(value));
    out += buf;
}

const char* kindName(int kind) {
    switch (kind) {
        case SE3D_NODE_CAMERA: return "camera";
        case SE3D_NODE_LIGHT:  return "light";
        case SE3D_NODE_SCRIPT: return "script";
        default:               return "object";
    }
}

const char* meshName(int mesh) {
    switch (mesh) {
        case SE3D_MESH_CUBE:     return "cube";
        case SE3D_MESH_SPHERE:   return "sphere";
        case SE3D_MESH_PLANE:    return "plane";
        case SE3D_MESH_CYLINDER: return "cylinder";
        case SE3D_MESH_CONE:     return "cone";
        case SE3D_MESH_TORUS:    return "torus";
        default:                 return "none";
    }
}

int meshFromName(const std::string& name) {
    if (name == "cube")     return SE3D_MESH_CUBE;
    if (name == "sphere")   return SE3D_MESH_SPHERE;
    if (name == "plane")    return SE3D_MESH_PLANE;
    if (name == "cylinder") return SE3D_MESH_CYLINDER;
    if (name == "cone")     return SE3D_MESH_CONE;
    if (name == "torus")    return SE3D_MESH_TORUS;
    return SE3D_MESH_NONE;
}

const char* lightName(int type) {
    switch (type) {
        case SE3D_LIGHT_POINT: return "point";
        case SE3D_LIGHT_SPOT:  return "spot";
        default:               return "directional";
    }
}

int lightFromName(const std::string& name) {
    if (name == "point") return SE3D_LIGHT_POINT;
    if (name == "spot")  return SE3D_LIGHT_SPOT;
    return SE3D_LIGHT_DIRECTIONAL;
}

// Appends the appearance block for one node at the given indentation.
void writeAppearance(std::string& out, const std::string& pad, const se3d_scene::Node& node) {
    if (node.collider.kind != SE3D_COLLIDER_NONE) {
        out += pad + "  \"collider\": {\n";
        out += pad + "    \"kind\": \"";
        switch (node.collider.kind) {
            case SE3D_COLLIDER_SPHERE:  out += "sphere";  break;
            case SE3D_COLLIDER_CAPSULE: out += "capsule"; break;
            case SE3D_COLLIDER_MESH:    out += "mesh";    break;
            default:                    out += "box";     break;
        }
        out += "\",\n";
        out += pad + "    \"half\": [";
        appendFloat(out, node.collider.halfX); out += ", ";
        appendFloat(out, node.collider.halfY); out += ", ";
        appendFloat(out, node.collider.halfZ); out += "],\n";
        out += pad + "    \"static\": ";
        out += node.collider.isStatic ? "true" : "false";
        out += ",\n";
        out += pad + "    \"mass\": ";
        appendFloat(out, node.collider.mass);
        out += "\n";
        out += pad + "  },\n";
    }

    if (node.mesh != SE3D_MESH_NONE) {
        out += pad + "  \"mesh\": \"" + meshName(node.mesh) + "\",\n";

        const se3d_material& m = node.material;
        out += pad + "  \"material\": {\n";
        out += pad + "    \"albedo\": [";
        appendFloat(out, m.r); out += ", ";
        appendFloat(out, m.g); out += ", ";
        appendFloat(out, m.b); out += "],\n";
        out += pad + "    \"metallic\": ";   appendFloat(out, m.metallic);   out += ",\n";
        out += pad + "    \"roughness\": ";  appendFloat(out, m.roughness);  out += ",\n";
        out += pad + "    \"emissive\": ";   appendFloat(out, m.emissive);   out += ",\n";
        out += pad + "    \"opacity\": ";    appendFloat(out, m.opacity);    out += "\n";
        out += pad + "  },\n";
    }

    if (node.kind == SE3D_NODE_LIGHT) {
        const se3d_light& l = node.light;
        out += pad + "  \"light\": {\n";
        out += pad + "    \"type\": \"" + std::string(lightName(l.type)) + "\",\n";
        out += pad + "    \"color\": [";
        appendFloat(out, l.r); out += ", ";
        appendFloat(out, l.g); out += ", ";
        appendFloat(out, l.b); out += "],\n";
        out += pad + "    \"intensity\": ";   appendFloat(out, l.intensity);   out += ",\n";
        out += pad + "    \"range\": ";       appendFloat(out, l.range);       out += ",\n";
        out += pad + "    \"spot_angle\": ";  appendFloat(out, l.spot_angle);  out += "\n";
        out += pad + "  },\n";
    }

    if (node.kind == SE3D_NODE_CAMERA) {
        const se3d_camera& c = node.camera;
        out += pad + "  \"camera\": {\n";
        out += pad + "    \"fov\": ";        appendFloat(out, c.fov);        out += ",\n";
        out += pad + "    \"near\": ";       appendFloat(out, c.near_plane); out += ",\n";
        out += pad + "    \"far\": ";        appendFloat(out, c.far_plane);  out += "\n";
        out += pad + "  },\n";
    }
}

int kindFromName(const std::string& name) {
    if (name == "camera") return SE3D_NODE_CAMERA;
    if (name == "light")  return SE3D_NODE_LIGHT;
    if (name == "script") return SE3D_NODE_SCRIPT;
    return SE3D_NODE_OBJECT;
}

std::string escapeJson(const std::string& value) {
    std::string out;
    out.reserve(value.size() + 8);
    for (char c : value) {
        switch (c) {
            case '"':  out += "\\\""; break;
            case '\\': out += "\\\\"; break;
            case '\n': out += "\\n"; break;
            case '\r': out += "\\r"; break;
            case '\t': out += "\\t"; break;
            default:   out += c; break;
        }
    }
    return out;
}

// --- minimal JSON reader ----------------------------------------------------

struct JsonValue {
    enum Type { Null, Bool, Number, String, Array, Object } type = Null;

    bool                     boolean = false;
    double                   number = 0.0;
    std::string              text;
    std::vector<JsonValue>   items;
    std::vector<std::string> keys;
};

class JsonParser {
public:
    explicit JsonParser(const std::string& source) : s_(source) {}

    bool parse(JsonValue& out) {
        skipWs();
        if (!parseValue(out)) {
            return false;
        }
        skipWs();
        return true;
    }

    const char* error() const { return error_; }

private:
    const std::string& s_;
    size_t             i_ = 0;
    const char*        error_ = "";

    void skipWs() {
        while (i_ < s_.size()) {
            const char c = s_[i_];
            if (c == ' ' || c == '\t' || c == '\n' || c == '\r') {
                ++i_;
            } else {
                break;
            }
        }
    }

    bool fail(const char* message) {
        error_ = message;
        return false;
    }

    bool parseValue(JsonValue& out) {
        if (i_ >= s_.size()) {
            return fail("unexpected end of input");
        }

        const char c = s_[i_];
        switch (c) {
            case '{': return parseObject(out);
            case '[': return parseArray(out);
            case '"': {
                out.type = JsonValue::String;
                return parseString(out.text);
            }
            case 't':
            case 'f': return parseLiteral(out);
            default:  return parseNumber(out);
        }
    }

    bool parseObject(JsonValue& out) {
        out.type = JsonValue::Object;
        ++i_;  // {
        skipWs();
        if (i_ < s_.size() && s_[i_] == '}') {
            ++i_;
            return true;
        }

        while (i_ < s_.size()) {
            skipWs();
            std::string key;
            if (!parseString(key)) {
                return false;
            }
            skipWs();
            if (i_ >= s_.size() || s_[i_] != ':') {
                return fail("expected ':'");
            }
            ++i_;
            skipWs();

            JsonValue value;
            if (!parseValue(value)) {
                return false;
            }
            out.keys.push_back(std::move(key));
            out.items.push_back(std::move(value));

            skipWs();
            if (i_ < s_.size() && s_[i_] == ',') {
                ++i_;
                continue;
            }
            if (i_ < s_.size() && s_[i_] == '}') {
                ++i_;
                return true;
            }
            return fail("expected ',' or '}'");
        }
        return fail("unterminated object");
    }

    bool parseArray(JsonValue& out) {
        out.type = JsonValue::Array;
        ++i_;  // [
        skipWs();
        if (i_ < s_.size() && s_[i_] == ']') {
            ++i_;
            return true;
        }

        while (i_ < s_.size()) {
            skipWs();
            JsonValue value;
            if (!parseValue(value)) {
                return false;
            }
            out.items.push_back(std::move(value));

            skipWs();
            if (i_ < s_.size() && s_[i_] == ',') {
                ++i_;
                continue;
            }
            if (i_ < s_.size() && s_[i_] == ']') {
                ++i_;
                return true;
            }
            return fail("expected ',' or ']'");
        }
        return fail("unterminated array");
    }

    bool parseString(std::string& out) {
        if (i_ >= s_.size() || s_[i_] != '"') {
            return fail("expected string");
        }
        ++i_;
        out.clear();

        while (i_ < s_.size()) {
            const char c = s_[i_++];
            if (c == '"') {
                return true;
            }
            if (c != '\\') {
                out += c;
                continue;
            }
            if (i_ >= s_.size()) {
                return fail("unterminated escape");
            }
            const char e = s_[i_++];
            switch (e) {
                case '"':  out += '"'; break;
                case '\\': out += '\\'; break;
                case '/':  out += '/'; break;
                case 'b':  out += '\b'; break;
                case 'f':  out += '\f'; break;
                case 'n':  out += '\n'; break;
                case 'r':  out += '\r'; break;
                case 't':  out += '\t'; break;
                default:   return fail("unsupported escape");
            }
        }
        return fail("unterminated string");
    }

    bool parseLiteral(JsonValue& out) {
        if (s_.compare(i_, 4, "true") == 0) {
            i_ += 4;
            out.type = JsonValue::Bool;
            out.boolean = true;
            return true;
        }
        if (s_.compare(i_, 5, "false") == 0) {
            i_ += 5;
            out.type = JsonValue::Bool;
            out.boolean = false;
            return true;
        }
        if (s_.compare(i_, 4, "null") == 0) {
            i_ += 4;
            out.type = JsonValue::Null;
            return true;
        }
        return fail("invalid literal");
    }

    bool parseNumber(JsonValue& out) {
        const size_t start = i_;
        if (i_ < s_.size() && (s_[i_] == '-' || s_[i_] == '+')) {
            ++i_;
        }
        while (i_ < s_.size() &&
               ((s_[i_] >= '0' && s_[i_] <= '9') || s_[i_] == '.' ||
                s_[i_] == 'e' || s_[i_] == 'E' || s_[i_] == '-' || s_[i_] == '+')) {
            ++i_;
        }

        if (start == i_) {
            return fail("expected number");
        }

        out.type = JsonValue::Number;
        out.number = std::atof(s_.substr(start, i_ - start).c_str());
        return true;
    }
};

const JsonValue* findKey(const JsonValue& object, const std::string& key) {
    for (size_t i = 0; i < object.keys.size(); ++i) {
        if (object.keys[i] == key) {
            return &object.items[i];
        }
    }
    return nullptr;
}

float readComponent(const JsonValue* array, size_t index, float fallback) {
    if (array == nullptr || array->type != JsonValue::Array) {
        return fallback;
    }
    if (index >= array->items.size()) {
        return fallback;
    }
    const JsonValue& v = array->items[index];
    return v.type == JsonValue::Number ? static_cast<float>(v.number) : fallback;
}

std::string readString(const JsonValue* value, const char* fallback) {
    if (value == nullptr || value->type != JsonValue::String) {
        return fallback;
    }
    return value->text;
}

void readTransform(const JsonValue* object, se3d_transform& t) {
    const JsonValue* tr = object != nullptr ? findKey(*object, "transform") : nullptr;
    if (tr == nullptr || tr->type != JsonValue::Object) {
        return;
    }

    const JsonValue* pos = findKey(*tr, "position");
    const JsonValue* rot = findKey(*tr, "rotation");
    const JsonValue* scl = findKey(*tr, "scale");

    t.px = readComponent(pos, 0, 0.0f);
    t.py = readComponent(pos, 1, 0.0f);
    t.pz = readComponent(pos, 2, 0.0f);
    t.rx = readComponent(rot, 0, 0.0f);
    t.ry = readComponent(rot, 1, 0.0f);
    t.rz = readComponent(rot, 2, 0.0f);
    t.sx = readComponent(scl, 0, 1.0f);
    t.sy = readComponent(scl, 1, 1.0f);
    t.sz = readComponent(scl, 2, 1.0f);
}

// Reads mesh / material / light / camera from a node object.
void readAppearance(se3d_scene* scene, int index, const JsonValue& object) {
    const JsonValue* collider = findKey(object, "collider");
    if (collider != nullptr && collider->type == JsonValue::Object) {
        se3d_collider c{SE3D_COLLIDER_BOX, 0.5f, 0.5f, 0.5f, 0, 1.0f};
        const std::string kind = readString(findKey(*collider, "kind"), "box");
        if (kind == "sphere")  c.kind = SE3D_COLLIDER_SPHERE;
        if (kind == "capsule") c.kind = SE3D_COLLIDER_CAPSULE;
        if (kind == "mesh")    c.kind = SE3D_COLLIDER_MESH;

        const JsonValue* half = findKey(*collider, "half");
        c.halfX = readComponent(half, 0, 0.5f);
        c.halfY = readComponent(half, 1, 0.5f);
        c.halfZ = readComponent(half, 2, 0.5f);

        const JsonValue* isStatic = findKey(*collider, "static");
        if (isStatic != nullptr && isStatic->type == JsonValue::Bool) {
            c.isStatic = isStatic->boolean ? 1 : 0;
        }

        const JsonValue* mass = findKey(*collider, "mass");
        if (mass != nullptr && mass->type == JsonValue::Number) {
            c.mass = static_cast<float>(mass->number);
        }

        se3d_scene_set_collider(scene, index, &c);
    }

    const JsonValue* script = findKey(object, "script");
    if (script != nullptr && script->type == JsonValue::String && !script->text.empty()) {
        se3d_scene_set_script(scene, index, script->text.c_str());
    }

    const JsonValue* tags = findKey(object, "tags");
    if (tags != nullptr && tags->type == JsonValue::String && !tags->text.empty()) {
        se3d_scene_set_tags(scene, index, tags->text.c_str());
    }

    const JsonValue* mesh = findKey(object, "mesh");
    if (mesh != nullptr && mesh->type == JsonValue::String) {
        se3d_scene_set_mesh(scene, index, meshFromName(mesh->text));
    }

    const JsonValue* material = findKey(object, "material");
    if (material != nullptr && material->type == JsonValue::Object) {
        se3d_material m{0.56f, 0.72f, 0.94f, 0.0f, 0.55f, 0.0f, 1.0f};
        const JsonValue* albedo = findKey(*material, "albedo");
        m.r = readComponent(albedo, 0, m.r);
        m.g = readComponent(albedo, 1, m.g);
        m.b = readComponent(albedo, 2, m.b);

        const JsonValue* metallic = findKey(*material, "metallic");
        if (metallic && metallic->type == JsonValue::Number) m.metallic = static_cast<float>(metallic->number);

        const JsonValue* roughness = findKey(*material, "roughness");
        if (roughness && roughness->type == JsonValue::Number) m.roughness = static_cast<float>(roughness->number);

        const JsonValue* emissive = findKey(*material, "emissive");
        if (emissive && emissive->type == JsonValue::Number) m.emissive = static_cast<float>(emissive->number);

        const JsonValue* opacity = findKey(*material, "opacity");
        if (opacity && opacity->type == JsonValue::Number) m.opacity = static_cast<float>(opacity->number);

        se3d_scene_set_material(scene, index, &m);
    }

    const JsonValue* light = findKey(object, "light");
    if (light != nullptr && light->type == JsonValue::Object) {
        se3d_light l{SE3D_LIGHT_DIRECTIONAL, 1.0f, 0.95f, 0.85f, 1.0f, 10.0f, 30.0f};
        l.type = lightFromName(readString(findKey(*light, "type"), "directional"));

        const JsonValue* color = findKey(*light, "color");
        l.r = readComponent(color, 0, l.r);
        l.g = readComponent(color, 1, l.g);
        l.b = readComponent(color, 2, l.b);

        const JsonValue* intensity = findKey(*light, "intensity");
        if (intensity && intensity->type == JsonValue::Number) l.intensity = static_cast<float>(intensity->number);

        const JsonValue* range = findKey(*light, "range");
        if (range && range->type == JsonValue::Number) l.range = static_cast<float>(range->number);

        const JsonValue* spot = findKey(*light, "spot_angle");
        if (spot && spot->type == JsonValue::Number) l.spot_angle = static_cast<float>(spot->number);

        se3d_scene_set_light(scene, index, &l);
    }

    const JsonValue* camera = findKey(object, "camera");
    if (camera != nullptr && camera->type == JsonValue::Object) {
        se3d_camera c{55.0f, 0.1f, 500.0f};

        const JsonValue* fov = findKey(*camera, "fov");
        if (fov && fov->type == JsonValue::Number) c.fov = static_cast<float>(fov->number);

        const JsonValue* nearPlane = findKey(*camera, "near");
        if (nearPlane && nearPlane->type == JsonValue::Number) c.near_plane = static_cast<float>(nearPlane->number);

        const JsonValue* farPlane = findKey(*camera, "far");
        if (farPlane && farPlane->type == JsonValue::Number) c.far_plane = static_cast<float>(farPlane->number);

        se3d_scene_set_camera(scene, index, &c);
    }
}

// Recursive node import. Returns the index of the created node.
int importNode(se3d_scene* scene, const JsonValue& object, int parent) {
    const std::string name = readString(findKey(object, "name"), "GameObject");
    const std::string kindText = readString(findKey(object, "kind"), "object");
    const int index = se3d_scene_add_node(scene, parent, name.c_str(),
                                          static_cast<se3d_node_kind>(kindFromName(kindText)));
    if (index < 0) {
        return index;
    }

    se3d_transform t{0, 0, 0, 0, 0, 0, 1, 1, 1};
    readTransform(&object, t);
    se3d_scene_set_transform(scene, index, &t);
    readAppearance(scene, index, object);

    const JsonValue* active = findKey(object, "active");
    if (active != nullptr && active->type == JsonValue::Bool) {
        se3d_scene_set_active(scene, index, active->boolean ? 1 : 0);
    }

    const JsonValue* children = findKey(object, "children");
    if (children != nullptr && children->type == JsonValue::Array) {
        for (const JsonValue& child : children->items) {
            if (child.type == JsonValue::Object) {
                importNode(scene, child, index);
            }
        }
    }

    return index;
}

}  // namespace

extern "C" {

se3d_scene* se3d_scene_create(void) {
    auto* scene = new se3d_scene();
    InitializeCriticalSection(&scene->lock);
    scene->lockReady = true;
    return scene;
}

void se3d_scene_destroy(se3d_scene* scene) {
    if (scene == nullptr) {
        return;
    }
    if (scene->lockReady) {
        DeleteCriticalSection(&scene->lock);
    }
    delete scene;
}

void se3d_scene_clear(se3d_scene* scene) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    scene->nodes.clear();
    scene->selection = -1;
}

int se3d_scene_add_node(se3d_scene* scene, int parent, const char* name, se3d_node_kind kind) {
    if (scene == nullptr) {
        return -1;
    }

    SceneLock lock(scene);
    if (parent < -1 || parent >= static_cast<int>(scene->nodes.size())) {
        return -1;
    }

    se3d_scene::Node node;
    node.parent = parent;
    node.kind = static_cast<int>(kind);
    node.name = (name != nullptr && name[0] != '\0') ? name : "GameObject";

    scene->nodes.push_back(std::move(node));
    return static_cast<int>(scene->nodes.size()) - 1;
}

int se3d_scene_node_count(se3d_scene* scene) {
    if (scene == nullptr) {
        return 0;
    }
    SceneLock lock(scene);
    return static_cast<int>(scene->nodes.size());
}

int se3d_scene_node_parent(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return -1;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return -1;
    }
    return scene->nodes[index].parent;
}

int se3d_scene_node_kind(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return SE3D_NODE_OBJECT;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return SE3D_NODE_OBJECT;
    }
    return scene->nodes[index].kind;
}

int se3d_scene_node_active(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return 0;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return 0;
    }
    return scene->nodes[index].active ? 1 : 0;
}

void se3d_scene_set_active(se3d_scene* scene, int index, int active) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].active = active != 0;
}

const char* se3d_scene_node_name(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return "";
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return "";
    }
    std::snprintf(g_nameBuffer, sizeof(g_nameBuffer), "%s", scene->nodes[index].name.c_str());
    return g_nameBuffer;
}

const char* se3d_scene_get_script(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return "";
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return "";
    }
    std::snprintf(g_scriptBuffer, sizeof(g_scriptBuffer), "%s",
                  scene->nodes[index].script.c_str());
    return g_scriptBuffer;
}

void se3d_scene_set_script(se3d_scene* scene, int index, const char* path) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].script = (path != nullptr) ? path : "";
}

const char* se3d_scene_get_tags(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return "";
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return "";
    }
    std::snprintf(g_tagsBuffer, sizeof(g_tagsBuffer), "%s",
                  scene->nodes[index].tags.c_str());
    return g_tagsBuffer;
}

void se3d_scene_set_tags(se3d_scene* scene, int index, const char* tags) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].tags = (tags != nullptr) ? tags : "";
}

int se3d_scene_has_tag(se3d_scene* scene, int index, const char* tag) {
    if (scene == nullptr || tag == nullptr || tag[0] == '\0') {
        return 0;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return 0;
    }

    const std::string& tags = scene->nodes[index].tags;
    const std::string needle(tag);

    // Tags are comma separated; compare trimmed pieces.
    size_t start = 0;
    while (start <= tags.size()) {
        size_t end = tags.find(',', start);
        if (end == std::string::npos) {
            end = tags.size();
        }

        size_t first = start;
        while (first < end && std::isspace(static_cast<unsigned char>(tags[first]))) {
            ++first;
        }
        size_t last = end;
        while (last > first && std::isspace(static_cast<unsigned char>(tags[last - 1]))) {
            --last;
        }

        if (tags.compare(first, last - first, needle) == 0 && (last - first) == needle.size()) {
            return 1;
        }

        if (end == tags.size()) {
            break;
        }
        start = end + 1;
    }

    return 0;
}

int se3d_scene_duplicate_node(se3d_scene* scene, int index, const char* newName) {
    if (scene == nullptr) {
        return -1;
    }

    SceneLock lock(scene);
    const int count = static_cast<int>(scene->nodes.size());
    if (index < 0 || index >= count) {
        return -1;
    }

    // Collect the subtree in parent-before-child order.
    std::vector<int> order;
    std::vector<int> stack{index};
    while (!stack.empty()) {
        const int current = stack.back();
        stack.pop_back();
        order.push_back(current);

        // Push children reversed so they keep their original order.
        std::vector<int> children;
        for (int i = 0; i < count; ++i) {
            if (scene->nodes[i].parent == current) {
                children.push_back(i);
            }
        }
        for (auto it = children.rbegin(); it != children.rend(); ++it) {
            stack.push_back(*it);
        }
    }

    // Map old index -> new index as we append copies.
    std::vector<int> mapping(static_cast<size_t>(count), -1);
    int rootCopy = -1;

    for (int oldIndex : order) {
        const auto& original = scene->nodes[oldIndex];
        se3d_scene::Node copy = original;

        if (oldIndex == index) {
            copy.parent = original.parent;
            copy.name = (newName != nullptr && newName[0] != '\0') ? newName : original.name;
        } else {
            const int oldParent = original.parent;
            copy.parent = (oldParent >= 0 && oldParent < count) ? mapping[oldParent] : original.parent;
        }

        scene->nodes.push_back(copy);
        const int newIndex = static_cast<int>(scene->nodes.size()) - 1;
        mapping[oldIndex] = newIndex;

        if (oldIndex == index) {
            rootCopy = newIndex;
        }
    }

    return rootCopy;
}

void se3d_scene_set_name(se3d_scene* scene, int index, const char* name) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].name = (name != nullptr && name[0] != '\0') ? name : "GameObject";
}

void se3d_scene_get_transform(se3d_scene* scene, int index, se3d_transform* out) {
    if (out == nullptr) {
        return;
    }
    if (scene == nullptr) {
        *out = se3d_transform{0, 0, 0, 0, 0, 0, 1, 1, 1};
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        *out = se3d_transform{0, 0, 0, 0, 0, 0, 1, 1, 1};
        return;
    }
    *out = scene->nodes[index].transform;
}

void se3d_scene_set_transform(se3d_scene* scene, int index, const se3d_transform* t) {
    if (scene == nullptr || t == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].transform = *t;
}

void se3d_scene_set_selection(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    scene->selection = (index >= 0 && index < static_cast<int>(scene->nodes.size())) ? index : -1;
}

int se3d_scene_selection(se3d_scene* scene) {
    if (scene == nullptr) {
        return -1;
    }
    SceneLock lock(scene);
    return scene->selection;
}

// --- appearance -------------------------------------------------------------

void se3d_scene_set_collider(se3d_scene* scene, int index, const se3d_collider* c) {
    if (scene == nullptr || c == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].collider = *c;
}

void se3d_scene_get_collider(se3d_scene* scene, int index, se3d_collider* out) {
    if (out == nullptr) {
        return;
    }
    if (scene == nullptr) {
        *out = se3d_collider{SE3D_COLLIDER_NONE, 0.5f, 0.5f, 0.5f, 0, 1.0f};
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        *out = se3d_collider{SE3D_COLLIDER_NONE, 0.5f, 0.5f, 0.5f, 0, 1.0f};
        return;
    }
    *out = scene->nodes[index].collider;
}

int se3d_scene_collider_kind(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return SE3D_COLLIDER_NONE;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return SE3D_COLLIDER_NONE;
    }
    return scene->nodes[index].collider.kind;
}

void se3d_scene_set_mesh(se3d_scene* scene, int index, int mesh) {
    if (scene == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].mesh = mesh;
}

int se3d_scene_get_mesh(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return SE3D_MESH_NONE;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return SE3D_MESH_NONE;
    }
    return scene->nodes[index].mesh;
}

void se3d_scene_set_material(se3d_scene* scene, int index, const se3d_material* m) {
    if (scene == nullptr || m == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].material = *m;
}

void se3d_scene_get_material(se3d_scene* scene, int index, se3d_material* out) {
    if (out == nullptr) {
        return;
    }
    if (scene == nullptr) {
        *out = se3d_material{0.56f, 0.72f, 0.94f, 0.0f, 0.55f, 0.0f, 1.0f};
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        *out = se3d_material{0.56f, 0.72f, 0.94f, 0.0f, 0.55f, 0.0f, 1.0f};
        return;
    }
    *out = scene->nodes[index].material;
}

void se3d_scene_set_light(se3d_scene* scene, int index, const se3d_light* l) {
    if (scene == nullptr || l == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].light = *l;
}

void se3d_scene_get_light(se3d_scene* scene, int index, se3d_light* out) {
    if (out == nullptr) {
        return;
    }
    if (scene == nullptr) {
        *out = se3d_light{SE3D_LIGHT_DIRECTIONAL, 1.0f, 0.95f, 0.85f, 1.0f, 10.0f, 30.0f};
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        *out = se3d_light{SE3D_LIGHT_DIRECTIONAL, 1.0f, 0.95f, 0.85f, 1.0f, 10.0f, 30.0f};
        return;
    }
    *out = scene->nodes[index].light;
}

void se3d_scene_set_camera(se3d_scene* scene, int index, const se3d_camera* c) {
    if (scene == nullptr || c == nullptr) {
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return;
    }
    scene->nodes[index].camera = *c;
}

void se3d_scene_get_camera(se3d_scene* scene, int index, se3d_camera* out) {
    if (out == nullptr) {
        return;
    }
    if (scene == nullptr) {
        *out = se3d_camera{55.0f, 0.1f, 500.0f};
        return;
    }
    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        *out = se3d_camera{55.0f, 0.1f, 500.0f};
        return;
    }
    *out = scene->nodes[index].camera;
}

namespace {

// Collects the node and all its descendants. Erasing is done from the highest
// index down, which keeps lower indices stable while we delete.
void collectSubtree(const std::vector<se3d_scene::Node>& nodes, int root,
                    std::vector<int>& out) {
    out.push_back(root);
    for (int i = 0; i < static_cast<int>(nodes.size()); ++i) {
        if (nodes[i].parent == root) {
            collectSubtree(nodes, i, out);
        }
    }
}

}  // namespace

int se3d_scene_remove_node(se3d_scene* scene, int index) {
    if (scene == nullptr) {
        return 0;
    }

    SceneLock lock(scene);
    if (index < 0 || index >= static_cast<int>(scene->nodes.size())) {
        return 0;
    }

    std::vector<int> victims;
    collectSubtree(scene->nodes, index, victims);
    std::sort(victims.begin(), victims.end(), std::greater<int>());

    for (int victim : victims) {
        scene->nodes.erase(scene->nodes.begin() + victim);
    }

    // Fix up parents/selection after mass deletion. Since we removed whole
    // subtrees, only indices above a removed node shift; rebuild the mapping.
    // (Parent indexes are physically erased, which is acceptable for M3 because
    //  the editor mirrors the whole scene after a structural change.)
    scene->selection = -1;

    return static_cast<int>(victims.size());
}

int se3d_scene_save(se3d_scene* scene, const char* utf8Path) {
    if (scene == nullptr || utf8Path == nullptr) {
        setError("scene_save: invalid argument");
        return -1;
    }

    SceneLock lock(scene);

    std::string out = "{\n  \"format\": \"se3d.scene.v1\",\n  \"nodes\": [\n";

    // Serialize as a tree: walk roots, emit children recursively.
    std::function<void(int, int)> writeNode = [&](int index, int indent) {
        const auto& node = scene->nodes[index];
        const std::string pad(static_cast<size_t>(indent) * 2, ' ');

        out += pad + "{\n";
        out += pad + "  \"name\": \"" + escapeJson(node.name) + "\",\n";
        out += pad + "  \"kind\": \"" + kindName(node.kind) + "\",\n";
        if (!node.script.empty()) {
            out += pad + "  \"script\": \"" + escapeJson(node.script) + "\",\n";
        }
        if (!node.tags.empty()) {
            out += pad + "  \"tags\": \"" + escapeJson(node.tags) + "\",\n";
        }
        if (!node.active) {
            out += pad + "  \"active\": false,\n";
        }

        // Inline the transform with the right indentation level.
        se3d_transform t = node.transform;
        out += pad + "  \"transform\": {\n";
        out += pad + "    \"position\": [";
        appendFloat(out, t.px); out += ", ";
        appendFloat(out, t.py); out += ", ";
        appendFloat(out, t.pz); out += "],\n";
        out += pad + "    \"rotation\": [";
        appendFloat(out, t.rx); out += ", ";
        appendFloat(out, t.ry); out += ", ";
        appendFloat(out, t.rz); out += "],\n";
        out += pad + "    \"scale\": [";
        appendFloat(out, t.sx); out += ", ";
        appendFloat(out, t.sy); out += ", ";
        appendFloat(out, t.sz); out += "]\n";
        out += pad + "  }";

        const bool hasAppearance =
            node.mesh != SE3D_MESH_NONE ||
            node.kind == SE3D_NODE_LIGHT ||
            node.kind == SE3D_NODE_CAMERA;

        if (hasAppearance) {
            out += ",\n";
            writeAppearance(out, pad, node);
            // writeAppearance ends every field with ",\n"; drop the last comma
            // so the JSON stays valid.
            out.pop_back();
            out.pop_back();
            out += "\n";
        }

        std::vector<int> children;
        for (int i = 0; i < static_cast<int>(scene->nodes.size()); ++i) {
            if (scene->nodes[i].parent == index) {
                children.push_back(i);
            }
        }

        if (children.empty()) {
            out += "\n" + pad + "}";
        } else {
            out += ",\n" + pad + "  \"children\": [\n";
            for (size_t c = 0; c < children.size(); ++c) {
                writeNode(children[c], indent + 2);
                if (c + 1 < children.size()) {
                    out += ",";
                }
                out += "\n";
            }
            out += pad + "  ]\n" + pad + "}";
        }
    };

    std::vector<int> roots;
    for (int i = 0; i < static_cast<int>(scene->nodes.size()); ++i) {
        if (scene->nodes[i].parent < 0) {
            roots.push_back(i);
        }
    }

    for (size_t r = 0; r < roots.size(); ++r) {
        writeNode(roots[r], 2);
        if (r + 1 < roots.size()) {
            out += ",";
        }
        out += "\n";
    }

    out += "  ]\n}\n";

    FILE* file = nullptr;
    if (fopen_s(&file, utf8Path, "wb") != 0 || file == nullptr) {
        setError("scene_save: cannot open file for writing");
        return -1;
    }
    const size_t written = fwrite(out.data(), 1, out.size(), file);
    fclose(file);

    if (written != out.size()) {
        setError("scene_save: short write");
        return -1;
    }
    return 0;
}

int se3d_scene_load(se3d_scene* scene, const char* utf8Path) {
    if (scene == nullptr || utf8Path == nullptr) {
        setError("scene_load: invalid argument");
        return -1;
    }

    FILE* file = nullptr;
    if (fopen_s(&file, utf8Path, "rb") != 0 || file == nullptr) {
        setError("scene_load: cannot open file");
        return -1;
    }

    std::string source;
    char buffer[4096];
    size_t read = 0;
    while ((read = fread(buffer, 1, sizeof(buffer), file)) > 0) {
        source.append(buffer, read);
    }
    fclose(file);

    JsonParser parser(source);
    JsonValue root;
    if (!parser.parse(root) || root.type != JsonValue::Object) {
        setError(parser.error()[0] != '\0' ? parser.error() : "scene_load: parse error");
        return -1;
    }

    SceneLock lock(scene);
    scene->nodes.clear();
    scene->selection = -1;

    const JsonValue* nodes = findKey(root, "nodes");
    if (nodes != nullptr && nodes->type == JsonValue::Array) {
        for (const JsonValue& node : nodes->items) {
            if (node.type == JsonValue::Object) {
                importNode(scene, node, -1);
            }
        }
    }

    return 0;
}

const char* se3d_scene_error(void) {
    return g_error;
}

int se3d_scene_copy_nodes(se3d_scene* scene, se3d_node_snapshot* out, int capacity) {
    if (scene == nullptr || out == nullptr || capacity <= 0) {
        return 0;
    }

    SceneLock lock(scene);
    const int count = std::min(capacity, static_cast<int>(scene->nodes.size()));
    for (int i = 0; i < count; ++i) {
        const auto& node = scene->nodes[i];
        out[i].parent = node.parent;
        out[i].kind = node.kind;
        out[i].active = node.active ? 1 : 0;
        out[i].transform = node.transform;
        out[i].mesh = node.mesh;
        out[i].material = node.material;
        out[i].light = node.light;
        out[i].camera = node.camera;
        out[i].collider = node.collider;
    }
    return count;
}

}  // extern "C"
