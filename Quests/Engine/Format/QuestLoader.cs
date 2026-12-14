// Came from VALtimaOnline, Quests/Core/Format/QuestLoader.cs.
// Changed: a folder's quest files are *.json (they were *.yml and *.yaml), and the stand-in text for an unreadable file is
// broken JSON instead of broken YAML.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace QuestMod.Quests.Engine
{
    // THE WHOLE LOAD, in the order of the design's section 4.4: parse every source, compile, check against the game, build the client view.
    // A source that is not JSON at all makes the load FAIL (ParseFailed): the caller keeps the catalog it has and reports the errors, so a broken
    // edit can never blank the quest list. Anything less (an unknown field, a missing id, a bad reference) switches off the quests it touches and
    // the rest go live.
    internal sealed class LoadResult
    {
        internal Catalog Catalog;
        internal Validator.Summary Summary;

        /// <summary>The text ServerSync carries to clients.</summary>
        internal string ClientJson = "";

        /// <summary>At least one source is not valid JSON: the previous catalog should stay.</summary>
        internal bool ParseFailed;

        internal DiagnosticList Diagnostics => Catalog.Diagnostics;
    }

    internal static class QuestLoader
    {
        internal static LoadResult Load(IEnumerable<QuestSource> sources, IGameIndex index, Action<Catalog> afterCompile = null)
        {
            var diags = new DiagnosticList();
            Catalog catalog = CatalogCompiler.Compile(sources, diags);
            afterCompile?.Invoke(catalog);   // the server's own rules for quests another mod registered (Server/OutsideQuests.cs): errors added here switch those quests off
            Validator.Summary summary = Validator.Validate(catalog, index);
            string json = ClientCatalog.Build(catalog);
            return new LoadResult { Catalog = catalog, Summary = summary, ClientJson = json, ParseFailed = catalog.SyntaxErrors > 0 };
        }

        // Every *.json under a folder, in path order, named by their path relative to it. A folder that does not exist has none.
        internal static List<QuestSource> ReadFolder(string folder, int layer, string label)
        {
            var list = new List<QuestSource>();
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return list;
            var files = new List<string>();
            // the pattern alone also matches longer endings ("x.json_old") on Windows, so the ending is checked too
            foreach (string found in Directory.GetFiles(folder, "*.json", SearchOption.AllDirectories))
                if (found.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) files.Add(found);
            files.Sort(StringComparer.Ordinal);
            string root = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string file in files)
            {
                string name = file.StartsWith(root, StringComparison.Ordinal) ? file.Substring(root.Length) : file;
                string text;
                try
                {
                    text = File.ReadAllText(file, Encoding.UTF8);
                }
                catch (Exception e)
                {
                    // an unreadable file is a failed load, not a silent gap: the broken text says so
                    text = "// could not read: " + e.Message.Replace('\r', ' ').Replace('\n', ' ') + "\n]";
                }
                list.Add(new QuestSource((string.IsNullOrEmpty(label) ? "" : label + "/") + name.Replace('\\', '/'), text, layer));
            }
            return list;
        }
    }
}
