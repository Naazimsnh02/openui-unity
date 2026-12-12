using System;
using System.Collections.Generic;
using System.Globalization;
using OpenUI.Lang;

namespace NeonOutpost
{
    /// <summary>What the loadout form configures. Parsed leniently from the apply_loadout mutation's arguments.</summary>
    public sealed class DroneLoadout
    {
        public string Paint = "cyan";
        public float ThrustPct = 60f;
        public bool Floodlights;
        public bool Shield;
        public readonly HashSet<string> Modules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static readonly string[] ModuleIds = { "salvage_claw", "cargo_pod", "scanner", "flare_pack" };

        /// <summary>
        /// Reads <c>{ paint, thrust_pct, floodlights, shield, modules }</c>. Keys are matched loosely and values may
        /// come as a form control would store them (a slider's <c>[90]</c>, a switch group's <c>{ shield: true }</c>,
        /// a checkbox group's object or list), so a live answer that names things slightly differently still works.
        /// </summary>
        public static DroneLoadout FromArgs(OuiObject args)
        {
            var l = new DroneLoadout();
            if (args == null) return l;
            foreach (var kv in args) l.Read(kv.Key, kv.Value);
            return l;
        }

        private void Read(string key, object value)
        {
            var k = key.ToLowerInvariant();
            if (value is OuiObject nested && !(k.Contains("module") || k.Contains("cargo") || k.Contains("payload")))
            {
                foreach (var kv in nested) Read(kv.Key, kv.Value);
                return;
            }
            if (k.Contains("paint") || k.Contains("color") || k.Contains("colour") || k.Contains("hull") || k.Contains("livery"))
            {
                var s = Text(value);
                if (!string.IsNullOrEmpty(s)) Paint = s;
            }
            else if (k.Contains("thrust") || k.Contains("power"))
            {
                if (Number(value) is double d) ThrustPct = (float)Math.Max(0, Math.Min(100, d));
            }
            else if (k.Contains("flood") || k.Contains("light"))
            {
                Floodlights = Bool(value);
            }
            else if (k.Contains("shield"))
            {
                Shield = Bool(value);
            }
            else if (k.Contains("module") || k.Contains("cargo") || k.Contains("payload"))
            {
                foreach (var id in Strings(value)) Modules.Add(id);
            }
        }

        private static string Text(object v)
        {
            if (v is string s) return s;
            if (v is OuiList list && list.Count > 0) return Text(list[0]);
            return null;
        }

        private static double? Number(object v)
        {
            if (v is double d) return d;
            if (v is string s && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var p)) return p;
            if (v is OuiList list && list.Count > 0) return Number(list[0]);
            return null;
        }

        private static bool Bool(object v)
        {
            if (v is bool b) return b;
            if (v is string s) return s == "true" || s == "on" || s == "yes";
            if (v is double d) return d != 0;
            if (v is OuiObject o) foreach (var kv in o) if (Bool(kv.Value)) return true;
            if (v is OuiList list) return list.Count > 0;
            return false;
        }

        private static IEnumerable<string> Strings(object v)
        {
            if (v is string s) yield return s;
            else if (v is OuiList list)
            {
                foreach (var item in list)
                    if (item is string str) yield return str;
            }
            else if (v is OuiObject o)
            {
                foreach (var kv in o)
                    if (Bool(kv.Value)) yield return kv.Key;
            }
        }

        public override string ToString() =>
            $"paint={Paint} thrust={ThrustPct:0} floodlights={Floodlights} shield={Shield} modules=[{string.Join(",", Modules)}]";
    }
}
