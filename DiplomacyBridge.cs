using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Localization;

namespace VassalAmbitions
{
    /// <summary>What a clan wants a Diplomacy faction to demand.</summary>
    internal enum DemandKind
    {
        Throne,      // the clan wants the crown for itself
        Abdication,  // the clan wants this ruler gone
        Secession    // the clan wants out of the kingdom
    }

    /// <summary>
    /// A soft link to the Diplomacy mod (Bannerlord.Diplomacy). This mod does not reference Diplomacy at compile time:
    /// everything is found by reflection when the game runs, so Vassal Ambitions loads fine without it and keeps working
    /// when a Diplomacy update moves things around (the link just reports that it could not connect).
    /// Diplomacy's own faction and civil war code does the real work; this class only creates factions and adds clans to them.
    /// </summary>
    internal static class DiplomacyBridge
    {
        private static bool _initDone;
        private static bool _ready;
        private static string _status = "not checked yet";

        private static Type _tCreate, _tJoin, _tStart, _tFaction, _tDemand, _tManager;
        private static MethodInfo _createApply, _createCan, _joinApply, _joinCan, _startApply;
        private static PropertyInfo _pDemand, _pKingdom, _pMembers, _pSponsor;
        private static Func<Kingdom, List<object>> _getFactions;
        private static string _factionSource = "none";
        private static Assembly _assembly;

        private const BindingFlags AllMembers = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static string Status
        {
            get { EnsureInit(); return _status; }
        }

        /// <summary>True when Diplomacy's civil war code was found and understood.</summary>
        public static bool Ready
        {
            get { EnsureInit(); return _ready; }
        }

        /// <summary>True when Diplomacy was found at all (even if the link could not make sense of it).</summary>
        public static bool Detected
        {
            get { EnsureInit(); return _tCreate != null; }
        }

        /// <summary>True when ambitions are being routed into Diplomacy's factions.</summary>
        public static bool Active
        {
            get { return AmbitionSettings.UseDiplomacyFactions != 0 && Ready; }
        }

        public static void Reset()
        {
            _initDone = false;
        }

        // ------------------------------------------------------------ discovery

        private static Type FindType(string fullName)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    Type t = a.GetType(fullName, false);
                    if (t != null) return t;
                }
                catch (Exception)
                {
                    // some assemblies refuse to be searched; skip them
                }
            }
            return null;
        }

        private static IEnumerable<Type> SafeTypes(Assembly a)
        {
            try
            {
                return a.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                return e.Types.Where(t => t != null);
            }
            catch (Exception)
            {
                return new Type[0];
            }
        }

        private static Type Unwrap(Type t)
        {
            if (t.IsByRef) t = t.GetElementType();
            return Nullable.GetUnderlyingType(t) ?? t;
        }

        private static MethodInfo PickStatic(Type type, string name, params Type[] needed)
        {
            if (type == null) return null;
            return type.GetMethods(BindingFlags.Public | BindingFlags.Static)
                .Where(m => m.Name == name)
                .Where(m => needed.All(n => m.GetParameters().Any(p => Unwrap(p.ParameterType) == n)))
                .OrderBy(m => m.GetParameters().Length)
                .FirstOrDefault();
        }

        private static void EnsureInit()
        {
            if (_initDone) return;
            _initDone = true;
            _ready = false;
            _getFactions = null;
            _factionSource = "none";

            try
            {
                _tCreate = FindType("Diplomacy.CivilWar.Actions.CreateFactionAction");
                _tJoin = FindType("Diplomacy.CivilWar.Actions.JoinFactionAction");
                _tStart = FindType("Diplomacy.CivilWar.Actions.StartRebellionAction");
                _tFaction = FindType("Diplomacy.CivilWar.Factions.RebelFaction");
                _tDemand = FindType("Diplomacy.CivilWar.Factions.RebelDemandType");
                _tManager = FindType("Diplomacy.CivilWar.RebelFactionManager");

                if (_tCreate == null || _tJoin == null || _tFaction == null || _tDemand == null)
                {
                    _status = "The Diplomacy mod was not found (or this version has no civil war factions).";
                    return;
                }

                _assembly = _tCreate.Assembly;
                _createApply = PickStatic(_tCreate, "Apply", typeof(Clan));
                _createCan = PickStatic(_tCreate, "CanApply", typeof(Clan));
                _joinApply = PickStatic(_tJoin, "Apply", typeof(Clan), _tFaction);
                _joinCan = PickStatic(_tJoin, "CanApply", typeof(Clan), _tFaction);
                _startApply = PickStatic(_tStart, "Apply", _tFaction);

                MapFactionProperties();
                _getFactions = FindFactionAccessor();

                var missing = new List<string>();
                if (_createApply == null) missing.Add("CreateFactionAction.Apply");
                if (_joinApply == null) missing.Add("JoinFactionAction.Apply");
                if (_pDemand == null) missing.Add("RebelFaction demand property");
                if (_pMembers == null) missing.Add("RebelFaction member list");
                if (_getFactions == null) missing.Add("a way to list a kingdom's factions");

                if (missing.Count > 0)
                {
                    _status = "Diplomacy was found but not understood (missing: " + string.Join(", ", missing)
                        + "). Run vassal_ambitions.diplomacy and send me diplomacy_api.txt.";
                    return;
                }

                _ready = true;
                _status = "Connected to Diplomacy " + _assembly.GetName().Version + " (factions found through " + _factionSource + ").";
            }
            catch (Exception e)
            {
                _status = "The Diplomacy link failed to start: " + e.Message;
            }
        }

        private static void MapFactionProperties()
        {
            _pDemand = _pKingdom = _pMembers = _pSponsor = null;
            var memberCandidates = new List<PropertyInfo>();

            foreach (PropertyInfo p in _tFaction.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (p.GetIndexParameters().Length > 0) continue;
                Type t = Unwrap(p.PropertyType);

                if (_pDemand == null && t == _tDemand) _pDemand = p;
                else if (_pKingdom == null && t == typeof(Kingdom)) _pKingdom = p;
                else if (_pSponsor == null && t == typeof(Clan)) _pSponsor = p;
                else if (t != typeof(string) && typeof(IEnumerable<Clan>).IsAssignableFrom(p.PropertyType)) memberCandidates.Add(p);
            }

            _pMembers = memberCandidates.FirstOrDefault(p => p.Name == "Clans" || p.Name == "Members")
                ?? memberCandidates.FirstOrDefault(p => p.Name.IndexOf("member", StringComparison.OrdinalIgnoreCase) >= 0)
                ?? memberCandidates.FirstOrDefault();
        }

        private static object GetManagerInstance()
        {
            if (_tManager == null) return null;
            try
            {
                foreach (PropertyInfo p in _tManager.GetProperties(AllMembers))
                    if (p.GetMethod != null && p.GetMethod.IsStatic && p.PropertyType == _tManager && p.GetIndexParameters().Length == 0)
                        return p.GetValue(null);
                foreach (FieldInfo f in _tManager.GetFields(AllMembers))
                    if (f.IsStatic && f.FieldType == _tManager) return f.GetValue(null);

                MethodInfo find = typeof(Campaign).GetMethods(BindingFlags.Public | BindingFlags.Instance)
                    .FirstOrDefault(m => m.Name == "GetCampaignBehavior" && m.IsGenericMethodDefinition);
                if (find != null && Campaign.Current != null)
                    return find.MakeGenericMethod(_tManager).Invoke(Campaign.Current, null);
            }
            catch (Exception)
            {
                // fall through: no manager instance
            }
            return null;
        }

        private static List<object> ToList(object value)
        {
            var list = new List<object>();
            IEnumerable e = value as IEnumerable;
            if (e == null) return list;
            foreach (object x in e) if (x != null) list.Add(x);
            return list;
        }

        private static List<object> FilterByKingdom(List<object> all, Kingdom kingdom)
        {
            return all.Where(f => KingdomOf(f) == kingdom).ToList();
        }

        private static Kingdom KingdomOf(object faction)
        {
            try
            {
                if (_pKingdom != null) return _pKingdom.GetValue(faction) as Kingdom;
                Clan sponsor = _pSponsor != null ? _pSponsor.GetValue(faction) as Clan : null;
                return sponsor != null ? sponsor.Kingdom : null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static Func<Kingdom, List<object>> FindFactionAccessor()
        {
            Type enumOfFaction = typeof(IEnumerable<>).MakeGenericType(_tFaction);

            // 1. a static (or extension) method anywhere in Diplomacy: Kingdom -> factions
            foreach (Type t in SafeTypes(_assembly))
            {
                if (!t.IsAbstract || !t.IsSealed) continue; // static classes only
                foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                {
                    ParameterInfo[] ps = m.GetParameters();
                    if (ps.Length == 1 && ps[0].ParameterType == typeof(Kingdom) && enumOfFaction.IsAssignableFrom(m.ReturnType))
                    {
                        MethodInfo method = m;
                        _factionSource = t.Name + "." + m.Name;
                        return k => ToList(method.Invoke(null, new object[] { k }));
                    }
                }
            }

            // 2. the faction manager
            if (_tManager == null) return null;

            foreach (MethodInfo m in _tManager.GetMethods(AllMembers))
            {
                ParameterInfo[] ps = m.GetParameters();
                if (ps.Length == 1 && ps[0].ParameterType == typeof(Kingdom) && enumOfFaction.IsAssignableFrom(m.ReturnType))
                {
                    MethodInfo method = m;
                    _factionSource = "RebelFactionManager." + m.Name;
                    return k =>
                    {
                        object target = method.IsStatic ? null : GetManagerInstance();
                        return method.IsStatic || target != null ? ToList(method.Invoke(target, new object[] { k })) : new List<object>();
                    };
                }
            }

            foreach (PropertyInfo p in _tManager.GetProperties(AllMembers))
            {
                if (p.GetIndexParameters().Length > 0 || p.GetMethod == null) continue;
                PropertyInfo prop = p;

                if (enumOfFaction.IsAssignableFrom(p.PropertyType))
                {
                    _factionSource = "RebelFactionManager." + p.Name + " (filtered by kingdom)";
                    return k =>
                    {
                        object target = prop.GetMethod.IsStatic ? null : GetManagerInstance();
                        if (!prop.GetMethod.IsStatic && target == null) return new List<object>();
                        return FilterByKingdom(ToList(prop.GetValue(target)), k);
                    };
                }

                // a dictionary keyed by kingdom
                if (typeof(IDictionary).IsAssignableFrom(p.PropertyType))
                {
                    _factionSource = "RebelFactionManager." + p.Name + " (by kingdom)";
                    return k =>
                    {
                        object target = prop.GetMethod.IsStatic ? null : GetManagerInstance();
                        if (!prop.GetMethod.IsStatic && target == null) return new List<object>();
                        IDictionary d = prop.GetValue(target) as IDictionary;
                        if (d == null || !d.Contains(k)) return new List<object>();
                        object entry = d[k];
                        return _tFaction.IsInstanceOfType(entry) ? new List<object> { entry } : ToList(entry);
                    };
                }
            }

            foreach (FieldInfo f in _tManager.GetFields(AllMembers))
            {
                FieldInfo field = f;
                if (enumOfFaction.IsAssignableFrom(f.FieldType))
                {
                    _factionSource = "RebelFactionManager." + f.Name + " (filtered by kingdom)";
                    return k =>
                    {
                        object target = field.IsStatic ? null : GetManagerInstance();
                        if (!field.IsStatic && target == null) return new List<object>();
                        return FilterByKingdom(ToList(field.GetValue(target)), k);
                    };
                }
                if (typeof(IDictionary).IsAssignableFrom(f.FieldType))
                {
                    _factionSource = "RebelFactionManager." + f.Name + " (by kingdom)";
                    return k =>
                    {
                        object target = field.IsStatic ? null : GetManagerInstance();
                        if (!field.IsStatic && target == null) return new List<object>();
                        IDictionary d = field.GetValue(target) as IDictionary;
                        if (d == null || !d.Contains(k)) return new List<object>();
                        object entry = d[k];
                        return _tFaction.IsInstanceOfType(entry) ? new List<object> { entry } : ToList(entry);
                    };
                }
            }
            return null;
        }

        // ------------------------------------------------------------ reading factions

        public static List<object> FactionsOf(Kingdom kingdom)
        {
            if (!Ready || kingdom == null) return new List<object>();
            try
            {
                return _getFactions(kingdom);
            }
            catch (Exception e)
            {
                Notifier.Trace("could not list factions of " + kingdom.Name + ": " + Inner(e).Message);
                return new List<object>();
            }
        }

        public static List<Clan> MembersOf(object faction)
        {
            try
            {
                IEnumerable<Clan> members = _pMembers.GetValue(faction) as IEnumerable<Clan>;
                return members != null ? members.Where(c => c != null).ToList() : new List<Clan>();
            }
            catch (Exception)
            {
                return new List<Clan>();
            }
        }

        public static string DemandOf(object faction)
        {
            try
            {
                object v = _pDemand.GetValue(faction);
                return v != null ? v.ToString() : "";
            }
            catch (Exception)
            {
                return "";
            }
        }

        public static object FactionOf(Clan clan)
        {
            if (clan == null || clan.Kingdom == null) return null;
            return FactionsOf(clan.Kingdom).FirstOrDefault(f => MembersOf(f).Contains(clan));
        }

        // ------------------------------------------------------------ acting

        private static string DemandName(DemandKind kind)
        {
            string[] names = Enum.GetNames(_tDemand);
            string[] keys;
            switch (kind)
            {
                case DemandKind.Throne: keys = new[] { "throne", "claim", "usurp", "crown", "abdic" }; break;
                case DemandKind.Abdication: keys = new[] { "abdic" }; break;
                default: keys = new[] { "secess", "secede" }; break;
            }
            foreach (string key in keys)
                foreach (string name in names)
                    if (name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0) return name;
            return null;
        }

        /// <summary>Fills a method's parameters: known objects by type, a name for text, false for flags, defaults for the rest.</summary>
        private static object[] BuildArgs(MethodInfo method, Dictionary<Type, object> known, string name)
        {
            ParameterInfo[] ps = method.GetParameters();
            object[] args = new object[ps.Length];
            var used = new HashSet<object>();

            for (int i = 0; i < ps.Length; i++)
            {
                Type declared = ps[i].ParameterType;
                if (declared.IsByRef)
                {
                    Type element = declared.GetElementType();
                    args[i] = element.IsValueType ? Activator.CreateInstance(element) : null;
                    continue;
                }

                Type t = Unwrap(declared);
                object value = null;
                bool filled = false;

                foreach (KeyValuePair<Type, object> kv in known)
                {
                    if (!used.Contains(kv.Value) && t.IsInstanceOfType(kv.Value))
                    {
                        value = kv.Value;
                        used.Add(kv.Value);
                        filled = true;
                        break;
                    }
                }

                if (!filled)
                {
                    if (t == typeof(TextObject)) value = new TextObject("{=!}" + name);
                    else if (t == typeof(string)) value = name;
                    else if (t == typeof(bool)) value = false;
                    else if (ps[i].HasDefaultValue) value = ps[i].DefaultValue;
                    else if (t == typeof(CampaignTime)) value = CampaignTime.Now;
                    else if (t.IsValueType) value = Activator.CreateInstance(t);
                }
                args[i] = value;
            }
            return args;
        }

        private static string OutReason(MethodInfo method, object[] args)
        {
            ParameterInfo[] ps = method.GetParameters();
            for (int i = 0; i < ps.Length; i++)
                if (ps[i].ParameterType.IsByRef && args[i] != null) return args[i].ToString();
            return "no reason given";
        }

        private static Exception Inner(Exception e)
        {
            while (e is TargetInvocationException && e.InnerException != null) e = e.InnerException;
            return e;
        }

        /// <summary>
        /// Puts the clan into a Diplomacy faction with the wanted demand: joins the biggest existing one in its kingdom,
        /// or starts one if there is none. Diplomacy's own rules (influence, cooldowns, tier) still apply and may refuse.
        /// </summary>
        public static bool TryJoinOrCreate(Clan clan, DemandKind kind, out string note)
        {
            note = "";
            if (!Ready) { note = _status; return false; }

            try
            {
                string demandName = DemandName(kind);
                if (demandName == null) { note = "this Diplomacy version has no matching demand for " + kind; return false; }

                List<object> factions = FactionsOf(clan.Kingdom);
                if (factions.Any(f => MembersOf(f).Contains(clan))) { note = "already in a faction"; return false; }

                object demand = Enum.Parse(_tDemand, demandName);
                object target = factions
                    .Where(f => string.Equals(DemandOf(f), demandName, StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => MembersOf(f).Count)
                    .FirstOrDefault();

                if (target != null)
                {
                    var known = new Dictionary<Type, object> { { typeof(Clan), clan }, { _tFaction, target } };
                    if (_joinCan != null)
                    {
                        object[] check = BuildArgs(_joinCan, known, "");
                        object allowed = _joinCan.Invoke(null, check);
                        if (allowed is bool && !(bool)allowed)
                        {
                            note = "Diplomacy would not let it join the " + demandName + " faction: " + OutReason(_joinCan, check);
                            return false;
                        }
                    }
                    _joinApply.Invoke(null, BuildArgs(_joinApply, known, ""));
                    note = "joined the existing " + demandName + " faction";
                    return true;
                }
                else
                {
                    var known = new Dictionary<Type, object> { { typeof(Clan), clan }, { _tDemand, demand } };
                    string name = clan.Name + " Faction";
                    if (_createCan != null)
                    {
                        object[] check = BuildArgs(_createCan, known, name);
                        object allowed = _createCan.Invoke(null, check);
                        if (allowed is bool && !(bool)allowed)
                        {
                            note = "Diplomacy would not let it start a " + demandName + " faction: " + OutReason(_createCan, check);
                            return false;
                        }
                    }
                    _createApply.Invoke(null, BuildArgs(_createApply, known, name));
                    note = "started a new " + demandName + " faction";
                    return true;
                }
            }
            catch (Exception e)
            {
                note = "error: " + Inner(e).Message;
                return false;
            }
        }

        /// <summary>Testing aid: starts the rebellion of the faction this clan belongs to.</summary>
        public static string StartRebellion(Clan clan)
        {
            if (!Ready) return _status;
            if (_startApply == null) return "This Diplomacy version has no StartRebellionAction.Apply the link could use.";
            try
            {
                object faction = FactionOf(clan);
                if (faction == null) return clan.Name + " is not in a Diplomacy faction.";
                _startApply.Invoke(null, BuildArgs(_startApply, new Dictionary<Type, object> { { _tFaction, faction } }, ""));
                return "Rebellion started for the faction of " + clan.Name + ".";
            }
            catch (Exception e)
            {
                return "Diplomacy refused: " + Inner(e).Message;
            }
        }

        // ------------------------------------------------------------ report for the console

        public static string BuildReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine(Status);
            if (!Detected) return sb.ToString();

            sb.AppendLine("Integration is " + (AmbitionSettings.UseDiplomacyFactions != 0 ? "on" : "off (UseDiplomacyFactions = 0)")
                + (Active ? ": ambitions are routed into Diplomacy's factions." : "."));

            if (_tDemand != null) sb.AppendLine("Demand types: " + string.Join(", ", Enum.GetNames(_tDemand)));

            if (Ready)
            {
                foreach (Kingdom k in Kingdom.All)
                {
                    if (k.IsEliminated) continue;
                    List<object> factions = FactionsOf(k);
                    if (factions.Count == 0) continue;
                    sb.AppendLine(k.Name + ":");
                    foreach (object f in factions)
                        sb.AppendLine("  " + DemandOf(f) + " faction: " + string.Join(", ", MembersOf(f).Select(c => c.Name.ToString())));
                }
            }

            try
            {
                string path = Path.Combine(SettingsFile.ModuleRoot(), "diplomacy_api.txt");
                File.WriteAllText(path, DumpApi());
                sb.AppendLine("Diplomacy's civil war API was written to " + path);
            }
            catch (Exception e)
            {
                sb.AppendLine("Could not write diplomacy_api.txt: " + e.Message);
            }
            return sb.ToString();
        }

        private static string DumpApi()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Diplomacy assembly: " + _assembly.GetName());
            sb.AppendLine("Link status: " + _status);
            sb.AppendLine();

            foreach (Type t in SafeTypes(_assembly).Where(x => x.FullName != null && x.FullName.StartsWith("Diplomacy.CivilWar") && x.IsPublic)
                         .OrderBy(x => x.FullName))
            {
                sb.AppendLine((t.IsEnum ? "enum " : t.IsInterface ? "interface " : "class ") + t.FullName);
                if (t.IsEnum)
                {
                    sb.AppendLine("    values: " + string.Join(", ", Enum.GetNames(t)));
                    continue;
                }

                const BindingFlags declared = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                foreach (PropertyInfo p in t.GetProperties(declared))
                    sb.AppendLine("    property " + p.PropertyType.Name + " " + p.Name);
                foreach (FieldInfo f in t.GetFields(declared))
                    sb.AppendLine("    field " + f.FieldType.Name + " " + f.Name);
                foreach (MethodInfo m in t.GetMethods(declared).Where(x => !x.IsSpecialName))
                {
                    string args = string.Join(", ", m.GetParameters().Select(p => p.ParameterType.Name + " " + p.Name));
                    sb.AppendLine("    " + (m.IsStatic ? "static " : "") + m.ReturnType.Name + " " + m.Name + "(" + args + ")");
                }
            }
            return sb.ToString();
        }
    }
}
