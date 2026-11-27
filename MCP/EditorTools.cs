using System.Reflection;
using System.Text;
using ADOFAI;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MCP;

internal sealed class ToolException : Exception {
    public ToolException(string message) : base(message) { }
}

internal static class EditorTools {
    // ---------- read ----------

    public static ToolResult State() {
        try {
            return ToolResult.Json(StateCore());
        } catch(Exception ex) {
            return ToolResult.Json(new JObject {
                ["editorOpen"] = scnEditor.instance != null,
                ["error"] = ex.GetBaseException().Message
            });
        }
    }

    private static JObject StateCore() {
        var ed = scnEditor.instance;
        var state = new JObject { ["editorOpen"] = ed != null && ed.customLevel != null && ed.levelData != null };
        if(ed == null || ed.customLevel == null || ed.levelData == null) {
            return state;
        }

        var level = ed.levelData;
        var camera = ed.camera;
        var controller = ADOBase.controller;
        var conductor = scrConductor.instance;

        state["levelPath"] = ed.customLevel.levelPath ?? "";
        state["song"] = level.song ?? "";
        state["songFilename"] = level.songFilename ?? "";
        state["artist"] = level.artist ?? "";
        state["author"] = level.author ?? "";
        state["bpm"] = level.bpm;
        state["offset"] = level.offset;
        state["pitch"] = level.pitch;
        state["volume"] = level.volume;
        state["version"] = level.version;
        state["oldLevel"] = level.isOldLevel;
        state["tileShape"] = level.tileShape.ToString();
        state["tiles"] = ed.floors.Count;
        state["selectedFloors"] = new JArray(ed.selectedFloors.Select(f => f.seqID));
        state["selectedDecorations"] = ed.selectedDecorations.Count;
        state["undo"] = ed.undoStates.Count;
        state["redo"] = ed.redoStates.Count;
        state["playMode"] = SafeBool(() => ed.playMode);
        if(controller != null) {
            state["paused"] = controller.paused;
            state["currentTile"] = controller.currentSeqID;
        }
        if(conductor != null && conductor.song != null) {
            state["songTime"] = conductor.song.time;
            state["songLength"] = conductor.song.clip != null ? conductor.song.clip.length : 0f;
            state["conductorBpm"] = conductor.bpm;
        }
        if(camera != null) {
            state["camera"] = new JObject {
                ["x"] = camera.transform.position.x,
                ["y"] = camera.transform.position.y,
                ["zoom"] = camera.orthographicSize
            };
        }
        state["dirty"] = SafeBool(() => {
            var property = typeof(scnEditor).GetProperty("unsavedChanges", BindingFlags.Instance | BindingFlags.NonPublic);
            return property != null && (bool)property.GetValue(ed);
        });

        return state;
    }

    public static ToolResult GetLevel() {
        return ToolResult.Text(Ed().levelData.Encode());
    }

    public static ToolResult GetFloors() {
        var ed = Ed();
        var level = ed.levelData;
        var selected = new HashSet<int>(ed.selectedFloors.Select(f => f.seqID));
        var eventsByFloor = new Dictionary<int, JArray>();
        var decorationsByFloor = new Dictionary<int, JArray>();

        for(int i = 0; i < level.levelEvents.Count; i++) {
            var ev = level.levelEvents[i];
            if(ev.floor < 0) {
                continue;
            }
            if(!eventsByFloor.TryGetValue(ev.floor, out var list)) {
                eventsByFloor[ev.floor] = list = new JArray();
            }
            list.Add(new JObject { ["index"] = i, ["type"] = ev.eventType.ToString() });
        }

        for(int i = 0; i < level.decorations.Count; i++) {
            var dec = level.decorations[i];
            if(dec.floor < 0) {
                continue;
            }
            if(!decorationsByFloor.TryGetValue(dec.floor, out var list)) {
                decorationsByFloor[dec.floor] = list = new JArray();
            }
            list.Add(new JObject { ["index"] = i, ["type"] = dec.eventType.ToString() });
        }

        var tiles = new JArray();
        foreach(var floor in ed.floors) {
            int id = floor.seqID;
            float angle = 0f;
            if(id >= 1 && id - 1 < level.angleData.Count) {
                angle = level.angleData[id - 1];
            }

            tiles.Add(new JObject {
                ["id"] = id,
                ["angle"] = angle,
                ["midSpin"] = floor.midSpin,
                ["fake"] = floor.isFake,
                ["speed"] = floor.speed,
                ["entryTime"] = floor.entryTime,
                ["selected"] = selected.Contains(id),
                ["events"] = eventsByFloor.TryGetValue(id, out var events) ? events : new JArray(),
                ["decorations"] = decorationsByFloor.TryGetValue(id, out var decorations) ? decorations : new JArray()
            });
        }

        return ToolResult.Json(new JObject {
            ["count"] = ed.floors.Count,
            ["selected"] = new JArray(ed.selectedFloors.Select(f => f.seqID)),
            ["tiles"] = tiles
        });
    }

    public static ToolResult GetEvents() {
        var ed = Ed();
        return ToolResult.Json(new JObject {
            ["actions"] = EventArray(ed.levelData.levelEvents),
            ["decorations"] = EventArray(ed.levelData.decorations)
        });
    }

    public static ToolResult GetEventTypes() {
        var actions = new JArray();
        var decorations = new JArray();
        var seen = new HashSet<LevelEventType>();
        if(GCS.levelEventsInfo != null) {
            foreach(var info in GCS.levelEventsInfo.Values.OrderBy(i => i.type.ToString(), StringComparer.Ordinal)) {
                if(info == null || !seen.Add(info.type)) {
                    continue;
                }
                if(info.isDecoration) {
                    decorations.Add(info.type.ToString());
                } else {
                    actions.Add(info.type.ToString());
                }
            }
        }

        return ToolResult.Json(new JObject { ["actions"] = actions, ["decorations"] = decorations });
    }

    public static ToolResult GetEventInfo(JObject arguments) {
        string type = Str(arguments, "type");
        var info = FindInfo(type);
        if(info == null) {
            throw new ToolException("event type not found: " + type);
        }

        var properties = new JArray();
        foreach(var pair in info.propertiesInfo.OrderBy(p => p.Value.order)) {
            var property = pair.Value;
            properties.Add(new JObject {
                ["name"] = pair.Key,
                ["type"] = property.type.ToString(),
                ["enumType"] = property.enumType?.Name,
                ["default"] = Token(property.value_default),
                ["enabledByDefault"] = property.startEnabled,
                ["canBeDisabled"] = property.canBeDisabled
            });
        }

        return ToolResult.Json(new JObject {
            ["type"] = info.type.ToString(),
            ["decoration"] = info.isDecoration,
            ["properties"] = properties
        });
    }

    // ---------- path editing ----------

    public static ToolResult AddFloor(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        var level = ed.levelData;
        if(level.isOldLevel) {
            throw new ToolException("legacy pathData levels are not supported; convert the level first");
        }

        int count = Math.Clamp(OptInt(arguments, "count") ?? 1, 1, 1000);
        int after = OptInt(arguments, "after") ?? DefaultFloor(ed);
        if(after < 0 || after >= ed.floors.Count) {
            throw new ToolException($"after out of range 0..{ed.floors.Count - 1}");
        }

        float angle = OptFloat(arguments, "angle") ?? 0f;

        using(new SaveStateScope(ed)) {
            Deselect(ed);
            for(int i = 0; i < count; i++) {
                level.angleData.Insert(after, angle);
            }

            foreach(var ev in AllObjects(ed)) {
                AdjustTileRefs(ev, after, count);
                ev.floor = FloorMath.ShiftFloorOnInsert(ev.floor, after, count);
            }

            ed.RemakePath();
            SelectRange(ed, after + 1, after + count);
        }

        return ToolResult.Json(new JObject {
            ["added"] = count,
            ["firstTile"] = after + 1,
            ["tiles"] = ed.floors.Count
        });
    }

    public static ToolResult RemoveFloor(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        if(ed.levelData.isOldLevel) {
            throw new ToolException("legacy pathData levels are not supported; convert the level first");
        }

        int index = OptInt(arguments, "index") ?? throw new ToolException("index is required");
        int count = Math.Clamp(OptInt(arguments, "count") ?? 1, 1, 1000);
        if(index < 1 || index >= ed.floors.Count) {
            throw new ToolException($"index out of range 1..{ed.floors.Count - 1}");
        }

        int removed = 0;
        using(new SaveStateScope(ed)) {
            Deselect(ed);
            while(removed < count && index < ed.floors.Count) {
                RemoveTile(ed, index);
                removed++;
            }

            ed.RemakePath();
            ed.UpdateDecorationObjects();
            SelectRange(ed, index, index);
        }

        return ToolResult.Json(new JObject {
            ["removed"] = removed,
            ["tiles"] = ed.floors.Count
        });
    }

    public static ToolResult SetFloor(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        if(ed.levelData.isOldLevel) {
            throw new ToolException("legacy pathData levels are not supported; convert the level first");
        }

        int index = OptInt(arguments, "index") ?? throw new ToolException("index is required");
        float angle = OptFloat(arguments, "angle") ?? throw new ToolException("angle is required");
        if(index < 1 || index >= ed.floors.Count) {
            throw new ToolException($"index out of range 1..{ed.floors.Count - 1}");
        }

        using(new SaveStateScope(ed)) {
            Deselect(ed);
            ed.levelData.angleData[index - 1] = angle;
            ed.RemakePath();
            SelectRange(ed, index, index);
        }

        return ToolResult.Json(new JObject { ["index"] = index, ["angle"] = angle });
    }

    public static ToolResult SetAngles(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        if(ed.levelData.isOldLevel) {
            throw new ToolException("legacy pathData levels are not supported; convert the level first");
        }

        var angles = arguments?["angles"] as JArray ?? throw new ToolException("angles array is required");
        int expected = ed.floors.Count - 1;
        if(angles.Count != expected) {
            throw new ToolException($"angles must contain exactly {expected} values");
        }

        var values = new float[angles.Count];
        for(int i = 0; i < angles.Count; i++) {
            values[i] = angles[i].Value<float>();
        }

        using(new SaveStateScope(ed)) {
            Deselect(ed);
            ed.levelData.angleData.Clear();
            ed.levelData.angleData.AddRange(values);

            ed.RemakePath();
            SelectRange(ed, 0, 0);
        }

        return ToolResult.Json(new JObject { ["tiles"] = ed.floors.Count });
    }

    public static ToolResult SelectFloor(JObject arguments) {
        var ed = Ed();
        int index = OptInt(arguments, "index") ?? throw new ToolException("index is required");
        if(index < 0 || index >= ed.floors.Count) {
            throw new ToolException($"index out of range 0..{ed.floors.Count - 1}");
        }

        int? to = OptInt(arguments, "to");
        bool jump = OptBool(arguments, "jump") ?? true;
        if(to.HasValue) {
            int end = Math.Clamp(to.Value, 0, ed.floors.Count - 1);
            ed.MultiSelectFloors(ed.floors[Math.Min(index, end)], ed.floors[Math.Max(index, end)]);
        } else {
            ed.SelectFloor(ed.floors[index], jump);
        }

        return ToolResult.Json(new JObject {
            ["selected"] = new JArray(ed.selectedFloors.Select(f => f.seqID))
        });
    }

    // ---------- events ----------

    public static ToolResult AddEvent(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        string type = Str(arguments, "type");
        int floor = OptInt(arguments, "floor") ?? DefaultFloor(ed);
        var fields = PropsToDict(arguments?["props"] as JObject);
        fields["eventType"] = type;
        fields["floor"] = floor;

        var ev = new LevelEvent(fields);
        if(ev.eventType == LevelEventType.None) {
            throw new ToolException("unknown event type: " + type);
        }

        var list = ListFor(ed, ev.IsDecoration ? "decoration" : "action");
        using(new SaveStateScope(ed)) {
            if(ev.IsDecoration) {
                ed.AddDecoration(ev);
            } else {
                ed.levelData.levelEvents.Add(ev);
                ed.ApplyEventsToFloors();
            }
        }

        return ToolResult.Json(new JObject {
            ["index"] = list.IndexOf(ev),
            ["kind"] = ev.IsDecoration ? "decoration" : "action",
            ["type"] = ev.eventType.ToString(),
            ["floor"] = ev.floor
        });
    }

    public static ToolResult UpdateEvent(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        string kind = Str(arguments, "kind", "action");
        var list = ListFor(ed, kind);
        int index = OptInt(arguments, "index") ?? throw new ToolException("index is required");
        if(index < 0 || index >= list.Count) {
            throw new ToolException($"index out of range 0..{list.Count - 1}");
        }

        var old = list[index];
        var fields = old.Encode();
        foreach(var pair in PropsToDict(arguments?["props"] as JObject)) {
            fields[pair.Key] = pair.Value;
        }
        fields["eventType"] = old.eventType.ToString();
        int floor = OptInt(arguments, "floor") ?? old.floor;
        if(floor != -1) {
            fields["floor"] = floor;
        }

        var updated = new LevelEvent(fields);
        if(updated.eventType == LevelEventType.None) {
            throw new ToolException("updated event has no valid eventType");
        }

        using(new SaveStateScope(ed)) {
            list[index] = updated;
            if(updated.IsDecoration) {
                ed.UpdateDecorationObjects();
            } else {
                ed.ApplyEventsToFloors();
            }
        }

        return ToolResult.Json(new JObject {
            ["index"] = index,
            ["kind"] = updated.IsDecoration ? "decoration" : "action",
            ["type"] = updated.eventType.ToString(),
            ["floor"] = updated.floor
        });
    }

    public static ToolResult RemoveEvent(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        string kind = Str(arguments, "kind", "action");
        var list = ListFor(ed, kind);
        int index = OptInt(arguments, "index") ?? throw new ToolException("index is required");
        if(index < 0 || index >= list.Count) {
            throw new ToolException($"index out of range 0..{list.Count - 1}");
        }

        var ev = list[index];
        using(new SaveStateScope(ed)) {
            if(ev.IsDecoration) {
                ed.RemoveEvent(ev);
            } else {
                list.RemoveAt(index);
                ed.ApplyEventsToFloors();
            }
        }

        return ToolResult.Json(new JObject { ["removed"] = index });
    }

    // ---------- settings / level ----------

    public static ToolResult SetSettings(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        var patch = PropsToDict(arguments?["settings"] as JObject);
        if(patch.Count == 0) {
            throw new ToolException("settings is required");
        }

        var settings = new Dictionary<string, object>();
        foreach(var settingsEvent in new[] {
            ed.levelData.levelSettings,
            ed.levelData.songSettings,
            ed.levelData.trackSettings,
            ed.levelData.backgroundSettings,
            ed.levelData.cameraSettings,
            ed.levelData.miscSettings,
            ed.levelData.eventSettings,
            ed.levelData.decorationSettings
        }) {
            foreach(var pair in settingsEvent.Encode(settings: true)) {
                settings[pair.Key] = pair.Value;
            }
        }

        foreach(var pair in patch) {
            settings[pair.Key] = pair.Value;
        }

        try {
            using(new SaveStateScope(ed)) {
                DecodeSettings(ed.levelData, settings);
            }
        } catch {
            SafeUndo(ed);
            throw;
        }

        ed.RemakePath();
        ed.UpdateSongAndLevelSettings();
        ed.customLevel.ReloadSong();
        return ToolResult.Json(new JObject { ["bpm"] = ed.levelData.bpm, ["offset"] = ed.levelData.offset });
    }

    public static ToolResult SetLevelJson(JObject arguments) {
        var ed = Ed();
        EnsureEditMode(ed);
        string json = Str(arguments, "json");
        if(string.IsNullOrWhiteSpace(json)) {
            throw new ToolException("json is required");
        }

        if(GDMiniJSON.Json.Deserialize(json) is not Dictionary<string, object> dict) {
            throw new ToolException("json must be a level object");
        }

        LoadResult status;
        try {
            using(new SaveStateScope(ed)) {
                Deselect(ed);
                ed.levelData.Decode(dict, out status);
            }
        } catch {
            SafeUndo(ed);
            throw;
        }

        if(status != LoadResult.Successful) {
            SafeUndo(ed);
            throw new ToolException("level decode failed: " + status);
        }

        ed.customLevel.RemakePath();
        ed.customLevel.ReloadAssets(true, false);
        ed.UpdateDecorationObjects();
        ed.UpdateSongAndLevelSettings();
        return ToolResult.Json(new JObject { ["tiles"] = ed.floors.Count });
    }

    // ---------- history / playback ----------

    public static ToolResult Undo() {
        var ed = Ed();
        EnsureEditMode(ed);
        ed.Undo();
        return ToolResult.Json(new JObject { ["undo"] = ed.undoStates.Count, ["redo"] = ed.redoStates.Count });
    }

    public static ToolResult Redo() {
        var ed = Ed();
        EnsureEditMode(ed);
        ed.Redo();
        return ToolResult.Json(new JObject { ["undo"] = ed.undoStates.Count, ["redo"] = ed.redoStates.Count });
    }

    public static ToolResult Play(JObject arguments) {
        var ed = Ed();
        if(ed.floors.Count < 2) {
            throw new ToolException("the level needs at least 2 tiles");
        }

        if(SafeBool(() => ed.playMode)) {
            ed.SwitchToEditMode();
        }

        int from = OptInt(arguments, "from") ?? (ed.selectedFloors.Count > 0 ? ed.selectedFloors[0].seqID : 0);
        from = Math.Clamp(from, 0, ed.floors.Count - 1);
        ed.SelectFloor(ed.floors[from], false);
        ed.Play();
        float speed = OptFloat(arguments, "speed") ?? 1f;
        if(speed > 0f) {
            ed.playbackSpeed = Math.Clamp(speed, 0.1f, 4f);
        }
        return ToolResult.Json(new JObject { ["playing"] = true, ["from"] = from, ["speed"] = ed.playbackSpeed });
    }

    public static ToolResult Stop() {
        var ed = Ed();
        bool wasPlaying = SafeBool(() => ed.playMode);
        if(wasPlaying) {
            ed.SwitchToEditMode();
        }
        return ToolResult.Json(new JObject { ["playing"] = false, ["wasPlaying"] = wasPlaying });
    }

    public static ToolResult SaveLevel(JObject arguments) {
        var ed = Ed();
        string path = Str(arguments, "path");
        if(!string.IsNullOrWhiteSpace(path)) {
            path = NormalizePath(path);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            ed.SaveLevelAs(false, path);
        } else {
            if(string.IsNullOrEmpty(ed.customLevel.levelPath)) {
                throw new ToolException("this level has no path yet; pass path");
            }
            ed.SaveLevel();
        }

        return ToolResult.Json(new JObject { ["path"] = ed.customLevel.levelPath ?? "" });
    }

    public static ToolResult LoadLevel(JObject arguments) {
        var ed = Ed();
        string path = NormalizePath(Str(arguments, "path"));
        if(!File.Exists(path)) {
            throw new ToolException("file not found: " + path);
        }

        ed.OpenLevel(path);
        return ToolResult.Json(new JObject { ["path"] = ed.customLevel.levelPath ?? path, ["tiles"] = ed.floors.Count });
    }

    public static ToolResult NewLevel(JObject arguments) {
        var ed = Ed();
        string path = NormalizePath(Str(arguments, "path"));
        bool force = OptBool(arguments, "force") ?? false;
        if(File.Exists(path) && !force) {
            throw new ToolException("file already exists; pass force:true to overwrite or choose another path");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, new LevelData().Encode(), new UTF8Encoding(false));
        ed.OpenLevel(path);
        return ToolResult.Json(new JObject { ["path"] = path, ["tiles"] = ed.floors.Count });
    }

    // ---------- view ----------

    public static ToolResult SetCamera(JObject arguments) {
        var ed = Ed();
        var camera = ed.camera != null ? ed.camera : Camera.main;
        if(camera == null) {
            throw new ToolException("no camera");
        }

        var position = camera.transform.position;
        float x = OptFloat(arguments, "x") ?? position.x;
        float y = OptFloat(arguments, "y") ?? position.y;
        float? zoom = OptFloat(arguments, "zoom");
        camera.transform.position = new Vector3(x, y, position.z);
        if(zoom.HasValue) {
            camera.orthographicSize = Math.Clamp(zoom.Value, 0.5f, 100f);
        }

        return ToolResult.Json(new JObject {
            ["x"] = camera.transform.position.x,
            ["y"] = camera.transform.position.y,
            ["zoom"] = camera.orthographicSize
        });
    }

    public static ToolResult Screenshot(JObject arguments) {
        var ed = Ed();
        var camera = ed.camera != null ? ed.camera : Camera.main;
        if(camera == null) {
            throw new ToolException("no camera");
        }

        int? tile = OptInt(arguments, "tile");
        if(tile.HasValue) {
            int index = Math.Clamp(tile.Value, 0, ed.floors.Count - 1);
            var position = ed.floors[index].transform.position;
            camera.transform.position = new Vector3(position.x, position.y, camera.transform.position.z);
        }

        int width = Math.Clamp(OptInt(arguments, "width") ?? Config.ScreenshotWidth, 64, 1920);
        float aspect = Math.Max(0.1f, camera.aspect);
        int height = Math.Clamp(Mathf.RoundToInt(width / aspect), 64, 1920);
        if(height == 1920) {
            width = Math.Clamp(Mathf.RoundToInt(height * aspect), 64, 1920);
        }

        var target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
        var previousTarget = camera.targetTexture;
        var previousActive = RenderTexture.active;
        try {
            camera.targetTexture = target;
            camera.Render();
            RenderTexture.active = target;

            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            var png = texture.EncodeToPNG();
            UnityEngine.Object.Destroy(texture);

            return ToolResult.Image(png, $"camera {width}x{height} at ({camera.transform.position.x:F1}, {camera.transform.position.y:F1}), zoom {camera.orthographicSize:F1}, tiles {ed.floors.Count}");
        } finally {
            camera.targetTexture = previousTarget;
            RenderTexture.active = previousActive;
            RenderTexture.ReleaseTemporary(target);
        }
    }

    // ---------- reflection ----------

    public static ToolResult Invoke(JObject arguments) {
        string typeName = Str(arguments, "type");
        string member = Str(arguments, "member");
        string targetName = Str(arguments, "target");
        var args = arguments?["args"] as JArray ?? new JArray();

        var type = FindType(typeName);
        object target = ResolveTarget(targetName, type);
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        Exception lastError = null;
        var methods = type.GetMethods(flags)
            .Where(m => m.Name == member)
            .OrderBy(m => Math.Abs(m.GetParameters().Length - args.Count))
            .ToList();

        foreach(var method in methods) {
            var parameters = method.GetParameters();
            if(args.Count > parameters.Length) {
                continue;
            }

            if(!method.IsStatic && target == null) {
                continue;
            }

            object[] values;
            try {
                values = new object[parameters.Length];
                for(int i = 0; i < parameters.Length; i++) {
                    if(i < args.Count) {
                        values[i] = ConvertArg(args[i], parameters[i].ParameterType);
                    } else if(parameters[i].HasDefaultValue) {
                        values[i] = parameters[i].DefaultValue;
                    } else {
                        values[i] = parameters[i].ParameterType.IsValueType ? Activator.CreateInstance(parameters[i].ParameterType) : null;
                    }
                }
            } catch(Exception ex) {
                lastError = ex;
                continue;
            }

            try {
                var result = method.Invoke(method.IsStatic ? null : target, values);
                return ToolResult.Json(new JObject { ["ok"] = true, ["result"] = Token(result) });
            } catch(TargetInvocationException ex) {
                throw new ToolException("invoke failed: " + (ex.InnerException?.Message ?? ex.Message));
            } catch(ArgumentException ex) {
                lastError = ex;
            }
        }

        var property = type.GetProperty(member, flags);
        if(property != null) {
            if(arguments.ContainsKey("value")) {
                property.SetValue(target, ConvertArg(arguments["value"], property.PropertyType));
                return ToolResult.Json(new JObject { ["ok"] = true });
            }
            return ToolResult.Json(new JObject { ["ok"] = true, ["result"] = Token(property.GetValue(target)) });
        }

        var field = type.GetField(member, flags);
        if(field != null) {
            if(arguments.ContainsKey("value")) {
                field.SetValue(target, ConvertArg(arguments["value"], field.FieldType));
                return ToolResult.Json(new JObject { ["ok"] = true });
            }
            return ToolResult.Json(new JObject { ["ok"] = true, ["result"] = Token(field.GetValue(target)) });
        }

        throw new ToolException(lastError != null
            ? $"no matching member: {member} ({lastError.Message})"
            : "member not found: " + member);
    }

    public static ToolResult ListMembers(JObject arguments) {
        string typeName = Str(arguments, "type");
        string filter = Str(arguments, "filter");
        var type = FindType(typeName);
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        var lines = new List<string>();

        foreach(var member in type.GetMembers(flags).OrderBy(m => m.Name, StringComparer.Ordinal)) {
            if(!string.IsNullOrWhiteSpace(filter) && member.Name.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) {
                continue;
            }

            switch(member.MemberType) {
                case MemberTypes.Method when member is MethodInfo method && !method.IsSpecialName:
                    lines.Add($"{(method.IsStatic ? "static " : "")}{method.ReturnType.Name} {method.Name}({string.Join(", ", method.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name))})");
                    break;
                case MemberTypes.Property when member is System.Reflection.PropertyInfo property:
                    lines.Add($"{(property.GetGetMethod(true)?.IsStatic == true ? "static " : "")}{property.PropertyType.Name} {property.Name} {{ get; {(property.CanWrite ? "set; " : "")}}}");
                    break;
                case MemberTypes.Field when member is FieldInfo field:
                    lines.Add($"{(field.IsStatic ? "static " : "")}{field.FieldType.Name} {field.Name}");
                    break;
            }
        }

        if(lines.Count > 800) {
            lines = lines.Take(800).ToList();
            lines.Add("... truncated");
        }

        return ToolResult.Text(string.Join("\n", lines));
    }

    public static ToolResult FindTypes(JObject arguments) {
        string query = Str(arguments, "query");
        if(string.IsNullOrWhiteSpace(query)) {
            throw new ToolException("query is required");
        }

        int limit = Math.Clamp(OptInt(arguments, "limit") ?? 50, 1, 200);
        var types = new JArray();
        bool truncated = false;

        foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()) {
            Type[] assemblyTypes;
            try {
                assemblyTypes = assembly.GetTypes();
            } catch {
                continue;
            }

            foreach(var type in assemblyTypes.OrderBy(t => t.FullName, StringComparer.Ordinal)) {
                if(type.FullName == null || type.FullName.IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0) {
                    continue;
                }

                types.Add(type.FullName);
                if(types.Count >= limit) {
                    truncated = true;
                    break;
                }
            }

            if(truncated) {
                break;
            }
        }

        return ToolResult.Json(new JObject { ["types"] = types, ["truncated"] = truncated });
    }

    // ---------- batch ----------

    public static ToolResult Batch(JObject arguments) {
        var calls = arguments?["calls"] as JArray ?? throw new ToolException("calls array is required");
        if(calls.Count > Config.MaxBatchCalls) {
            throw new ToolException($"batch is limited to {Config.MaxBatchCalls} calls");
        }

        var results = new JArray();
        foreach(var item in calls) {
            if(item is not JObject call) {
                results.Add(new JObject { ["ok"] = false, ["error"] = "call must be an object" });
                continue;
            }

            var name = Str(call, "tool");
            try {
                if(name == "batch") {
                    throw new ToolException("nested batch is not allowed");
                }

                var result = ToolCatalog.Call(name, call["arguments"] as JObject ?? new JObject());
                var entry = new JObject { ["tool"] = name, ["ok"] = !result.IsError };
                if(result.IsError) {
                    entry["error"] = result.TextContent();
                } else {
                    entry["result"] = result.Structured ?? (JToken)new JValue(result.TextContent());
                }
                results.Add(entry);
            } catch(Exception ex) {
                results.Add(new JObject {
                    ["tool"] = name,
                    ["ok"] = false,
                    ["error"] = ex.GetBaseException().Message
                });
            }
        }

        return ToolResult.Json(new JObject { ["results"] = results });
    }

    // ---------- helpers ----------

    private static scnEditor Ed() {
        var ed = scnEditor.instance;
        if(ed == null || ed.customLevel == null || ed.levelData == null) {
            throw new ToolException("the level editor is not open");
        }
        return ed;
    }

    private static void EnsureEditMode(scnEditor ed) {
        if(SafeBool(() => ed.playMode)) {
            ed.SwitchToEditMode();
        }
    }

    private static void Deselect(scnEditor ed) {
        ed.DeselectFloors(true);
        ed.DeselectAllDecorations();
    }

    private static void SafeUndo(scnEditor ed) {
        try {
            ed.Undo();
        } catch {
            // Best-effort rollback after a failed decode.
        }
    }

    private static int DefaultFloor(scnEditor ed) {
        return ed.selectedFloors.Count > 0 ? ed.selectedFloors.Max(f => f.seqID) : ed.floors.Count - 1;
    }

    private static void SelectRange(scnEditor ed, int from, int to) {
        from = Math.Clamp(from, 0, ed.floors.Count - 1);
        to = Math.Clamp(to, 0, ed.floors.Count - 1);
        if(from > to) {
            (from, to) = (to, from);
        }

        if(from == to) {
            ed.SelectFloor(ed.floors[from], false);
        } else {
            ed.MultiSelectFloors(ed.floors[from], ed.floors[to]);
        }
    }

    private static IEnumerable<LevelEvent> AllObjects(scnEditor ed) {
        foreach(var ev in ed.levelData.levelEvents) {
            yield return ev;
        }
        foreach(var dec in ed.levelData.decorations) {
            yield return dec;
        }
    }

    private static void AdjustTileRefs(LevelEvent ev, int at, int delta) {
        Adjust("startTile", true);
        Adjust("endTile", false);

        void Adjust(string key, bool start) {
            if(!ev.TryGet<Tuple<int, TileRelativeTo>>(key, out var tile)) {
                return;
            }

            if(start && tile.Item2 == TileRelativeTo.Start && tile.Item1 > at) {
                ev[key] = new Tuple<int, TileRelativeTo>(FloorMath.ShiftStartRef(tile.Item1, at, delta), tile.Item2);
            } else if(!start && tile.Item2 == TileRelativeTo.End && tile.Item1 <= at) {
                ev[key] = new Tuple<int, TileRelativeTo>(FloorMath.ShiftEndRef(tile.Item1, at, delta), tile.Item2);
            }
        }
    }

    private static void RemoveTile(scnEditor ed, int index) {
        var level = ed.levelData;
        foreach(var ev in AllObjects(ed).Where(e => e.floor == index).ToList()) {
            AdjustTileRefs(ev, index, -1);
        }

        level.levelEvents.RemoveAll(e => e.floor == index);
        level.decorations.RemoveAll(e => e.floor == index);

        foreach(var ev in AllObjects(ed)) {
            ev.floor = FloorMath.ShiftFloorOnRemove(ev.floor, index);
            AdjustTileRefs(ev, index, -1);
        }

        level.angleData.RemoveAt(index - 1);
    }

    private static List<LevelEvent> ListFor(scnEditor ed, string kind) {
        if(kind == "action") {
            return ed.levelData.levelEvents;
        }
        if(kind == "decoration") {
            return ed.levelData.decorations;
        }
        throw new ToolException("kind must be action or decoration");
    }

    private static JArray EventArray(List<LevelEvent> list) {
        var result = new JArray();
        for(int i = 0; i < list.Count; i++) {
            var ev = list[i];
            JObject fields;
            try {
                fields = JObject.FromObject(ev.Encode());
            } catch {
                fields = new JObject();
            }

            fields["index"] = i;
            fields["eventType"] = ev.eventType.ToString();
            fields["floor"] = ev.floor;
            fields["active"] = ev.active;
            fields["visible"] = ev.visible;
            fields["locked"] = ev.locked;
            result.Add(fields);
        }

        return result;
    }

    private static LevelEventInfo FindInfo(string type) {
        if(GCS.levelEventsInfo != null) {
            if(GCS.levelEventsInfo.TryGetValue(type, out var info)) {
                return info;
            }
            foreach(var pair in GCS.levelEventsInfo) {
                if(pair.Value != null && pair.Value.type.ToString() == type) {
                    return pair.Value;
                }
            }
        }

        if(GCS.settingsInfo != null) {
            if(GCS.settingsInfo.TryGetValue(type, out var info)) {
                return info;
            }
            foreach(var pair in GCS.settingsInfo) {
                if(pair.Value != null && pair.Value.type.ToString() == type) {
                    return pair.Value;
                }
            }
        }

        return null;
    }

    private static void DecodeSettings(LevelData level, Dictionary<string, object> settings) {
        level.levelSettings.Decode(settings, "LevelSettings", true);
        level.songSettings.Decode(settings, "SongSettings", true);
        level.trackSettings.Decode(settings, "TrackSettings", true);
        level.backgroundSettings.Decode(settings, "BackgroundSettings", true);
        level.cameraSettings.Decode(settings, "CameraSettings", true);
        level.miscSettings.Decode(settings, "MiscSettings", true);
        level.eventSettings.Decode(settings, "EventSettings", true);
        level.decorationSettings.Decode(settings, "DecorationSettings", true);
    }

    private static Dictionary<string, object> PropsToDict(JObject props) {
        if(props == null || !props.HasValues) {
            return new Dictionary<string, object>();
        }

        if(GDMiniJSON.Json.Deserialize(props.ToString(Formatting.None)) is Dictionary<string, object> dict) {
            return dict;
        }

        throw new ToolException("props must be a JSON object");
    }

    private static string NormalizePath(string path) {
        if(string.IsNullOrWhiteSpace(path)) {
            throw new ToolException("path is required");
        }

        path = path.Trim();
        if(path.StartsWith("~/")) {
            path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path.Substring(2));
        }

        return Path.GetFullPath(path);
    }

    private static string Str(JObject arguments, string key, string fallback = null) {
        var token = arguments?[key];
        return token == null || token.Type == JTokenType.Null ? fallback : token.ToString();
    }

    private static int? OptInt(JObject arguments, string key) {
        var token = arguments?[key];
        return token == null || token.Type == JTokenType.Null ? null : token.Value<int>();
    }

    private static float? OptFloat(JObject arguments, string key) {
        var token = arguments?[key];
        return token == null || token.Type == JTokenType.Null ? null : token.Value<float>();
    }

    private static bool? OptBool(JObject arguments, string key) {
        var token = arguments?[key];
        return token == null || token.Type == JTokenType.Null ? null : token.Value<bool>();
    }

    private static bool SafeBool(Func<bool> fn) {
        try {
            return fn();
        } catch {
            return false;
        }
    }

    private static JToken Token(object value) {
        if(value == null) {
            return JValue.CreateNull();
        }
        if(value is JToken token) {
            return token;
        }
        if(value is string text) {
            return new JValue(text);
        }
        if(value is UnityEngine.Object unityObject) {
            return new JValue(unityObject == null ? "null" : $"{unityObject.name} ({unityObject.GetType().Name})");
        }
        if(value is Enum) {
            return new JValue(value.ToString());
        }

        try {
            return JToken.FromObject(value);
        } catch {
            return new JValue(value.ToString());
        }
    }

    private static object ConvertArg(JToken token, Type type) {
        if(token == null || token.Type == JTokenType.Null) {
            return type.IsValueType ? Activator.CreateInstance(type) : null;
        }

        var target = Nullable.GetUnderlyingType(type) ?? type;
        if(target == typeof(string)) {
            return token.Type == JTokenType.String ? token.Value<string>() : token.ToString(Formatting.None);
        }
        if(target == typeof(bool)) {
            return token.Value<bool>();
        }
        if(target == typeof(int)) {
            return token.Value<int>();
        }
        if(target == typeof(long)) {
            return token.Value<long>();
        }
        if(target == typeof(float)) {
            return token.Value<float>();
        }
        if(target == typeof(double)) {
            return token.Value<double>();
        }
        if(target.IsEnum) {
            return Enum.Parse(target, token.ToString(), true);
        }
        if(target == typeof(Vector2)) {
            return token.Type == JTokenType.Object
                ? new Vector2(token["x"]?.Value<float>() ?? 0f, token["y"]?.Value<float>() ?? 0f)
                : new Vector2(token[0].Value<float>(), token[1].Value<float>());
        }
        if(target == typeof(Vector3)) {
            return token.Type == JTokenType.Object
                ? new Vector3(token["x"]?.Value<float>() ?? 0f, token["y"]?.Value<float>() ?? 0f, token["z"]?.Value<float>() ?? 0f)
                : new Vector3(token[0].Value<float>(), token[1].Value<float>(), token[2].Value<float>());
        }
        if(target == typeof(Color)) {
            if(token.Type == JTokenType.String && ColorUtility.TryParseHtmlString(token.Value<string>(), out var color)) {
                return color;
            }
            if(token.Type == JTokenType.Object) {
                return new Color(token["r"]?.Value<float>() ?? 0f, token["g"]?.Value<float>() ?? 0f, token["b"]?.Value<float>() ?? 0f, token["a"]?.Value<float>() ?? 1f);
            }
            if(token is JArray colorArray) {
                return new Color(colorArray[0].Value<float>(), colorArray[1].Value<float>(), colorArray[2].Value<float>(), colorArray.Count > 3 ? colorArray[3].Value<float>() : 1f);
            }
            return new Color(token[0].Value<float>(), token[1].Value<float>(), token[2].Value<float>(), 1f);
        }

        return token.ToObject(target);
    }

    private static readonly Dictionary<string, Type> TypeCache = new();

    private static Type FindType(string name) {
        if(string.IsNullOrWhiteSpace(name)) {
            throw new ToolException("type is required");
        }

        lock(TypeCache) {
            if(TypeCache.TryGetValue(name, out var cached)) {
                return cached;
            }
        }

        Type found = null;
        foreach(var assembly in AppDomain.CurrentDomain.GetAssemblies()) {
            try {
                found = assembly.GetType(name, false);
                if(found != null) {
                    break;
                }

                foreach(var candidate in assembly.GetTypes()) {
                    if(candidate.Name == name || candidate.FullName == name) {
                        found = candidate;
                        break;
                    }
                }
            } catch {
                // some dynamic assemblies throw on GetTypes
            }

            if(found != null) {
                break;
            }
        }

        if(found == null) {
            throw new ToolException("type not found: " + name);
        }

        lock(TypeCache) {
            TypeCache[name] = found;
        }
        return found;
    }

    private static object ResolveTarget(string name, Type type) {
        if(string.IsNullOrWhiteSpace(name)) {
            return null;
        }

        var parts = name.Split('.');
        object current = ResolveRoot(parts[0], type);
        for(int i = 1; i < parts.Length; i++) {
            if(current == null) {
                throw new ToolException("target is null at: " + parts[i]);
            }

            var currentType = current.GetType();
            var property = currentType.GetProperty(parts[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if(property != null) {
                current = property.GetValue(current);
                continue;
            }

            var field = currentType.GetField(parts[i], BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if(field == null) {
                throw new ToolException($"member not found on {currentType.Name}: {parts[i]}");
            }
            current = field.GetValue(current);
        }

        return current;
    }

    private static object ResolveRoot(string name, Type type) {
        switch(name) {
            case "editor":
                return scnEditor.instance;
            case "game":
                return ADOBase.customLevel;
            case "conductor":
                return scrConductor.instance;
            case "controller":
                return scrController.instance;
            case "levelData":
                return scnEditor.instance?.levelData;
            case "camera":
                return scnEditor.instance?.camera;
            case "selectedFloor":
                return scnEditor.instance != null && scnEditor.instance.selectedFloors.Count > 0
                    ? scnEditor.instance.selectedFloors[0]
                    : null;
            case "song":
                return scrConductor.instance?.song;
            case "instance": {
                    var property = type.GetProperty("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if(property != null) {
                        return property.GetValue(null);
                    }
                    var field = type.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    return field?.GetValue(null);
                }
            default:
                throw new ToolException("unknown target root: " + name);
        }
    }
}
