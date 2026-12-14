// Came from VALtimaOnline, Quests/Core/Format/CatalogCompiler.cs.
// Changed: a source is parsed as JSON (QuestFileReader.cs) in place of a YAML stream, so a file holds one value and there are
// no several documents in one file; the format message no longer names the old mod. Merging, defaults, chains, givers: as they were.
using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace QuestMod.Quests.Engine
{
    // TURNS QUEST FILES INTO A CATALOG. Each source is parsed on its own (a JSON error in one file never hides the others), defaults and chains are
    // expanded, and the quests and givers of every file are merged by id: a duplicate in the same layer is an error and the later one is
    // ignored; a higher layer (the server's own files over the mod's shipped ones) replaces a lower one and says so. What this does not do is
    // check anything against the game: that is Validator, which runs next and switches off what fails.
    //
    // A file's root is a block with these fields (all optional): format, defaults, givers, quests, chains. A root `chain:` block, a root list of
    // quests, and a `chain:` item inside `quests:` are read too, because Oathbound's files and the design's examples use all three.
    internal static class CatalogCompiler
    {
        private static readonly HashSet<string> ChainStepKeys = MakeStepKeys();

        private static HashSet<string> MakeStepKeys()
        {
            var keys = new HashSet<string>(QuestParser.DefaultableKeys, StringComparer.Ordinal);
            keys.Remove("requires");    // a chain's `requires` gates its first step only; later steps follow the step before
            keys.Remove("rewards");
            keys.Remove("on_accept");
            keys.Remove("on_complete");
            keys.Remove("on_abandon");
            keys.Remove("on_fail");
            keys.Remove("on_death");
            return keys;
        }

        private sealed class ParsedFile
        {
            internal string Name;
            internal int Layer;
            internal readonly List<QuestDef> Quests = new List<QuestDef>();
            internal readonly List<GiverDef> Givers = new List<GiverDef>();

            /// <summary>The file is not JSON at all.</summary>
            internal bool Broken;
        }

        internal static Catalog Compile(IEnumerable<QuestSource> sources, DiagnosticList diagnostics)
        {
            var catalog = new Catalog { Diagnostics = diagnostics };
            var list = new List<QuestSource>();
            foreach (QuestSource s in sources)
                if (s != null) list.Add(s);
            list.Sort((a, b) =>
            {
                int c = a.Layer.CompareTo(b.Layer);
                return c != 0 ? c : string.CompareOrdinal(a.Name ?? "", b.Name ?? "");
            });

            var questLayer = new Dictionary<string, int>(StringComparer.Ordinal);
            var giverLayer = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (QuestSource source in list)
            {
                ParsedFile file = ParseSource(source, diagnostics);
                if (file.Broken) catalog.SyntaxErrors++;
                foreach (GiverDef g in file.Givers) MergeGiver(catalog, g, file, giverLayer, diagnostics);
                foreach (QuestDef q in file.Quests) MergeQuest(catalog, q, file, questLayer, diagnostics);
            }

            ResolveOffers(catalog, diagnostics);
            return catalog;
        }

        private static void MergeQuest(Catalog catalog, QuestDef q, ParsedFile file, Dictionary<string, int> layers, DiagnosticList diags)
        {
            QuestDef existing = catalog.Find(q.Id);
            if (existing == null)
            {
                catalog.AddQuest(q);
                layers[q.Id] = file.Layer;
                return;
            }
            if (layers[q.Id] == file.Layer)
            {
                diags.Error(q.Pos, q.Id, $"the quest '{q.Id}' is already defined at {existing.Pos}; this one is ignored");
                return;
            }
            diags.Info(q.Pos, q.Id, $"replaces the quest '{q.Id}' defined at {existing.Pos}");
            catalog.ReplaceQuest(q);
            layers[q.Id] = file.Layer;
        }

        private static void MergeGiver(Catalog catalog, GiverDef g, ParsedFile file, Dictionary<string, int> layers, DiagnosticList diags)
        {
            GiverDef existing = catalog.FindGiver(g.Id);
            if (existing == null)
            {
                catalog.AddGiver(g);
                layers[g.Id] = file.Layer;
                return;
            }
            if (layers[g.Id] == file.Layer)
            {
                diags.Error(g.Pos, null, $"the giver '{g.Id}' is already defined at {existing.Pos}; this one is ignored");
                return;
            }
            diags.Info(g.Pos, null, $"replaces the giver '{g.Id}' defined at {existing.Pos}");
            catalog.ReplaceGiver(g);
            layers[g.Id] = file.Layer;
        }

        // A giver's `offers:` list is the quests it offers: the same as each of them saying `giver:` (which is how a KG profile arrives).
        private static void ResolveOffers(Catalog catalog, DiagnosticList diags)
        {
            foreach (GiverDef g in catalog.Givers)
            {
                foreach (string id in g.Offers)
                {
                    QuestDef q = catalog.Find(id);
                    if (q == null)
                    {
                        diags.Error(g.Pos, null, $"the giver '{g.Id}' offers the quest '{id}', which does not exist");
                        continue;
                    }
                    if (!q.GiverIds.Contains(g.Id)) q.GiverIds.Add(g.Id);
                }
            }
        }

        // ---- one source -----------------------------------------------------------------------------------------------------------------

        private static ParsedFile ParseSource(QuestSource source, DiagnosticList diags)
        {
            var file = new ParsedFile { Name = source.Name ?? "(quests)", Layer = source.Layer };
            string text = (source.Text ?? "").TrimStart('\uFEFF');
            var ctx = new JsonContext(file.Name, diags);

            JToken root;
            try
            {
                // a parse error changes nothing: the file contributes no quests, and the message names its place
                if (!ctx.Load(text, out root))
                {
                    file.Broken = true;
                    return file;
                }
            }
            catch (Exception e)
            {
                diags.Error(new SourcePos(file.Name, 0, 0), null, "the file could not be read: " + e.Message);
                file.Broken = true;
                return file;
            }
            if (root == null) return file;   // nothing but space and comments

            try
            {
                ReadDocument(root, ctx, file);
            }
            catch (Exception e)
            {
                diags.Error(new SourcePos(file.Name, 0, 0), ctx.QuestId, "internal error while reading the file: " + e.GetType().Name + ": " + e.Message);
            }
            ctx.QuestId = null;
            return file;
        }

        private static void ReadDocument(JToken root, JsonContext ctx, ParsedFile file)
        {
            if (root is JArray seq)
            {
                foreach (JToken item in seq) ReadQuestOrChain(item, ctx, file, null);
                return;
            }

            JsonMap map = JsonMap.Of(root, ctx, "the file");
            if (map == null) return;

            int? format = map.TakeInt("format", 0, 1000);
            if (format != null && format.Value != 1)
            {
                ctx.Error(map.KeyNode("format"), $"this file is format {format.Value}; this version of the mod reads format 1");
                return;
            }

            JsonMap defaults = null;
            JToken defaultsNode = map.Take("defaults");
            if (defaultsNode != null) defaults = ReadDefaults(defaultsNode, ctx);

            JToken givers = map.Take("givers");
            if (givers != null) ReadGivers(givers, ctx, file);

            JToken quests = map.Take("quests");
            if (quests != null)
            {
                var qs = quests as JArray;
                if (qs == null) ctx.Error(quests, $"'quests' must be a list, not {JsonMap.Describe(quests)}");
                else
                    foreach (JToken item in qs) ReadQuestOrChain(item, ctx, file, defaults);
            }

            JToken chains = map.Take("chains");
            if (chains != null)
            {
                var cs = chains as JArray;
                if (cs == null) ctx.Error(chains, $"'chains' must be a list, not {JsonMap.Describe(chains)}");
                else
                    foreach (JToken item in cs) ReadQuestOrChain(item, ctx, file, defaults, true);
            }

            // a chain written straight at the root (the design's example): whatever is left of the root is the chain
            if (map.HasOwn("chain"))
            {
                ReadChain(map, ctx, file, defaults);
                return;
            }

            map.Finish("a quest file");
        }

        // The `defaults:` block: only the fields a quest can take from it. Anything else is an error with the nearest known word.
        private static JsonMap ReadDefaults(JToken node, JsonContext ctx)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'defaults'");
            if (m == null) return null;
            foreach (string key in m.Keys)
            {
                if (QuestParser.DefaultableKeys.Contains(key)) continue;
                string best = null;
                int bestDistance = 3;
                foreach (string known in QuestParser.DefaultableKeys)
                {
                    int d = JsonText.Distance(key, known);
                    if (d < bestDistance)
                    {
                        bestDistance = d;
                        best = known;
                    }
                }
                ctx.Error(m.KeyNode(key), $"'{key}' cannot be a default" + (best != null ? $" (did you mean '{best}'?)" : ": a default can only fill in " + string.Join(", ", Sorted(QuestParser.DefaultableKeys))));
            }
            return m;
        }

        private static List<string> Sorted(IEnumerable<string> words)
        {
            var list = new List<string>(words);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static void ReadQuestOrChain(JToken item, JsonContext ctx, ParsedFile file, JsonMap defaults, bool chainOnly = false)
        {
            JsonMap m = JsonMap.Of(item, ctx, chainOnly ? "a chain" : "a quest");
            if (m == null) return;
            if (m.HasOwn("chain") || chainOnly)
            {
                ReadChain(m, ctx, file, defaults);
                return;
            }
            m.SetFallback(defaults, QuestParser.DefaultableKeys);
            QuestDef q = QuestParser.ReadQuest(m, ctx, file.Name);
            m.Finish("a quest");
            ctx.QuestId = null;
            if (q != null) file.Quests.Add(q);
        }

        // ---- chains ---------------------------------------------------------------------------------------------------------------------

        // `chain: id`, `giver`, `requires` (gates the first step), `handoff`, any default field, and `steps:`. Every step after the first requires
        // the one before it and stays hidden until then; the step before it hands over to it (the next-quest hand-over, offered by the turn-in NPC).
        private static void ReadChain(JsonMap chain, JsonContext ctx, ParsedFile file, JsonMap defaults)
        {
            string chainId = chain.TakeString("chain");
            if (string.IsNullOrWhiteSpace(chainId) || !JsonText.IsValidId(chainId.Trim()))
            {
                ctx.Error(chain.KeyNode("chain") ?? chain.Node, "a chain needs an id: lower case letters, digits, underscore, dot and minus");
                return;
            }
            chainId = chainId.Trim();
            chain.SetFallback(defaults, QuestParser.DefaultableKeys);

            JToken requiresNode = chain.Take("requires");
            RequirementDef chainRequires = requiresNode != null ? QuestParser.ReadRequires(requiresNode, ctx, "the chain's 'requires'") : null;

            Handoff handoff = Handoff.Offer;
            string handoffText = chain.TakeString("handoff");
            if (handoffText != null)
            {
                switch (handoffText.Trim().ToLowerInvariant())
                {
                    case "offer": handoff = Handoff.Offer; break;
                    case "auto": handoff = Handoff.Auto; break;
                    case "none": case "false": handoff = Handoff.None; break;
                    default: ctx.Error(chain.KeyNode("handoff"), $"'handoff' must be offer, auto or none, not '{handoffText}'"); break;
                }
            }

            JToken stepsNode = chain.Take("steps");
            var steps = stepsNode as JArray;
            if (steps == null || steps.Count == 0)
            {
                ctx.Error(stepsNode ?? chain.Node, $"the chain '{chainId}' needs a 'steps' list");
                return;
            }

            QuestDef previous = null;
            int index = 0;
            foreach (JToken stepNode in steps)
            {
                JsonMap sm = JsonMap.Of(stepNode, ctx, "a chain step");
                if (sm == null)
                {
                    index++;
                    continue;
                }
                sm.SetFallback(chain, ChainStepKeys);
                QuestDef q = QuestParser.ReadQuest(sm, ctx, file.Name);
                sm.Finish("a chain step");
                if (q != null)
                {
                    q.ChainId = chainId;
                    q.ChainIndex = index;
                    if (index == 0) q.Requires = AllOf(chainRequires, q.Requires, q.Pos);
                    if (previous != null)
                    {
                        var after = new RequirementDef { Kind = RequirementKind.Completed, Names = new List<string> { previous.Id }, Pos = q.Pos };
                        q.Requires = AllOf(after, q.Requires, q.Pos);
                        if (previous.NextId == null)
                        {
                            previous.NextId = q.Id;
                            previous.Handoff = handoff;
                        }
                    }
                    file.Quests.Add(q);
                    previous = q;
                }
                ctx.QuestId = null;
                index++;
            }

            // the chain's own words are all consumed by the steps or by the lines above
            foreach (string key in ChainOnlyKeys) chain.MarkUsed(key);
            foreach (string key in QuestParser.DefaultableKeys) chain.MarkUsed(key);
            chain.Finish("a chain");
        }

        private static readonly string[] ChainOnlyKeys = { "chain", "steps", "format", "defaults", "givers", "quests", "chains" };

        private static RequirementDef AllOf(RequirementDef a, RequirementDef b, SourcePos pos)
        {
            if (a == null) return b;
            if (b == null) return a;
            var all = new RequirementDef { Kind = RequirementKind.All, Pos = pos };
            all.Children.Add(a);
            all.Children.Add(b);
            return all;
        }

        // ---- givers ---------------------------------------------------------------------------------------------------------------------

        private static void ReadGivers(JToken node, JsonContext ctx, ParsedFile file)
        {
            JsonMap m = JsonMap.Of(node, ctx, "'givers'");
            if (m == null) return;
            foreach (string id in m.Keys)
            {
                JToken body = m.Take(id);
                JToken keyNode = m.KeyNode(id);
                if (!JsonText.IsValidId(id))
                {
                    ctx.Error(keyNode, $"the giver id '{id}' is not allowed: use lower case letters, digits, underscore, dot and minus");
                    continue;
                }
                GiverDef g = ReadGiver(id, body, keyNode, ctx);
                if (g != null) file.Givers.Add(g);
            }
        }

        private static GiverDef ReadGiver(string id, JToken body, JToken keyNode, JsonContext ctx)
        {
            var g = new GiverDef { Id = id, Pos = ctx.Pos(keyNode) };
            if (body == null)
            {
                ctx.Warn(keyNode, $"the giver '{id}' has no npc or role, so it offers nothing anywhere");
                g.Unbound = true;
                return g;
            }
            JsonMap m = JsonMap.Of(body, ctx, "the giver '" + id + "'");
            if (m == null) return null;

            bool todo = false;
            foreach (string n in Words(m.TakeStringList("npc"), m.TakeStringList("npcs")))
            {
                if (string.Equals(n, "TODO", StringComparison.OrdinalIgnoreCase)) todo = true;
                else if (!g.Npcs.Contains(n)) g.Npcs.Add(n);
            }
            foreach (string r in Words(m.TakeStringList("role"), m.TakeStringList("roles")))
            {
                if (string.Equals(r, "TODO", StringComparison.OrdinalIgnoreCase)) todo = true;
                else if (RoleRef.TryParse(r, out RoleRef role)) g.Roles.Add(role);
                else ctx.Error(m.KeyNode("role") ?? m.KeyNode("roles") ?? body, $"the role '{r}' is not understood: write Role@town (for example Herald@meadowstead) or just Role");
            }
            g.Name = m.TakeString("name");
            g.NothingText = m.TakeString("nothing_text");
            string offer = m.TakeString("offer");
            if (offer != null)
            {
                switch (offer.Trim().ToLowerInvariant())
                {
                    case "list": g.Offer = OfferMode.List; break;
                    case "random": g.Offer = OfferMode.Random; break;
                    default: ctx.Error(m.KeyNode("offer"), $"'offer' must be list or random, not '{offer}'"); break;
                }
            }
            List<string> offers = m.TakeStringList("offers");
            if (offers != null)
                foreach (string q in offers)
                {
                    string t = (q ?? "").Trim();
                    if (t.Length > 0 && !g.Offers.Contains(t)) g.Offers.Add(t);
                }
            m.Finish("a giver");

            if (g.Npcs.Count == 0 && g.Roles.Count == 0)
            {
                g.Unbound = true;
                ctx.Warn(keyNode, todo
                    ? $"the giver '{id}' is not bound to an NPC yet (TODO): it offers nothing until it is"
                    : $"the giver '{id}' has no npc or role, so it offers nothing anywhere");
            }
            else if (todo) g.Unbound = false;
            return g;
        }

        private static IEnumerable<string> Words(List<string> a, List<string> b)
        {
            var list = new List<string>();
            if (a != null)
                foreach (string s in a)
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s.Trim());
            if (b != null)
                foreach (string s in b)
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s.Trim());
            return list;
        }
    }
}
