// QuestConvert <from> <to> [--force]
//   <from>  one .yml/.yaml file, or a folder (every .yml/.yaml under it, the same paths under <to>)
//   <to>    the .json file, or the folder
// What a file says is kept as the old reader read it: a plain empty, ~ or null is null; true/false and plain numbers stay what
// they are; everything else is text. The file's comments (credit lines live there) are kept, together, at the top. A file with
// several YAML documents becomes several files (name.json, name.2.json, ...): a JSON quest file holds one value.
// An existing file is not overwritten without --force. Exit 0 done, 1 something could not be converted (nothing is written for
// that file), 2 wrong arguments.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using YamlDotNet.Core;
using YamlDotNet.Core.Tokens;
using YamlDotNet.RepresentationModel;

static class Program
{
    static int Main(string[] args)
    {
        bool force = args.Contains("--force");
        string[] paths = args.Where(a => a != "--force").ToArray();
        if (paths.Length != 2)
        {
            Console.WriteLine("usage: QuestConvert <file.yml | folder> <file.json | folder> [--force]");
            return 2;
        }
        var work = new List<KeyValuePair<string, string>>();
        if (Directory.Exists(paths[0]))
        {
            string root = Path.GetFullPath(paths[0]).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            foreach (string file in Directory.GetFiles(root, "*.*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal))
                if (IsYaml(file)) work.Add(new KeyValuePair<string, string>(file, Path.Combine(paths[1], Path.ChangeExtension(file.Substring(root.Length), ".json"))));
        }
        else if (File.Exists(paths[0]))
            work.Add(new KeyValuePair<string, string>(paths[0], paths[1]));
        if (work.Count == 0)
        {
            Console.WriteLine("nothing to convert at " + paths[0]);
            return 2;
        }

        int done = 0, failed = 0;
        foreach (var w in work)
        {
            try
            {
                List<string> outputs = Convert(File.ReadAllText(w.Key, Encoding.UTF8), Path.GetFileName(w.Key));
                var names = new List<string>();
                for (int i = 0; i < outputs.Count; i++)
                    names.Add(i == 0 ? w.Value : Path.ChangeExtension(w.Value, "." + (i + 1).ToString(CultureInfo.InvariantCulture) + ".json"));
                string there = force ? null : names.FirstOrDefault(File.Exists);
                if (there != null) throw new IOException(there + " exists already (--force overwrites)");
                for (int i = 0; i < outputs.Count; i++)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(names[i])));
                    File.WriteAllText(names[i], outputs[i], new UTF8Encoding(false));
                }
                if (outputs.Count > 1) Console.WriteLine($"{w.Key}: {outputs.Count} documents, written as {outputs.Count} files");
                done++;
            }
            catch (Exception e)
            {
                Console.WriteLine($"FAILED {w.Key}: {e.Message}");
                failed++;
            }
        }
        Console.WriteLine($"==== {done} of {work.Count} files converted, {failed} failed");
        return failed == 0 ? 0 : 1;
    }

    static bool IsYaml(string file) =>
        file.EndsWith(".yml", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase);

    static List<string> Convert(string yaml, string name)
    {
        yaml = yaml.TrimStart('﻿');
        var head = new StringBuilder();
        List<string> comments = Comments(yaml);
        if (comments.Count > 0)
        {
            head.Append("// The comments of ").Append(name).Append(":\n");
            foreach (string c in comments) head.Append("// ").Append(c).Append('\n');
        }

        var stream = new YamlStream();
        stream.Load(new StringReader(yaml));
        var outputs = new List<string>();
        foreach (YamlDocument doc in stream.Documents)
            outputs.Add((outputs.Count == 0 ? head.ToString() : "") + Write(Token(doc.RootNode, 0)));
        if (outputs.Count == 0) outputs.Add(head.ToString());   // only comments: a file that says nothing, as before
        return outputs;
    }

    static List<string> Comments(string yaml)
    {
        var list = new List<string>();
        var scanner = new Scanner(new StringReader(yaml), false);
        while (scanner.MoveNext())
            if (scanner.Current is Comment c) list.Add(c.Value.Replace('\r', ' ').Replace('\n', ' '));
        return list;
    }

    static JToken Token(YamlNode node, int depth)
    {
        if (depth > 40) throw new InvalidDataException("nested more than 40 deep (an alias that contains itself?)");
        if (node is YamlMappingNode map)
        {
            var o = new JObject();
            foreach (var kv in map.Children)
            {
                string key = (kv.Key as YamlScalarNode)?.Value;
                if (key == null) throw new InvalidDataException($"line {kv.Key.Start.Line}: a key must be a plain word");
                o.Add(key, Token(kv.Value, depth + 1));
            }
            return o;
        }
        if (node is YamlSequenceNode seq)
        {
            var a = new JArray();
            foreach (YamlNode item in seq.Children) a.Add(Token(item, depth + 1));
            return a;
        }
        return Scalar((YamlScalarNode)node);
    }

    static JToken Scalar(YamlScalarNode s)
    {
        string v = s.Value ?? "";
        if (s.Style != ScalarStyle.Plain) return new JValue(v);
        if (v.Length == 0 || v == "~" || string.Equals(v, "null", StringComparison.OrdinalIgnoreCase)) return JValue.CreateNull();
        if (v == "true") return new JValue(true);
        if (v == "false") return new JValue(false);
        // a number only when the number written back is the very same text, so no word changes on the way through
        if (Regex.IsMatch(v, @"^-?(0|[1-9][0-9]*)$") && long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out long n)) return new JValue(n);
        if (Regex.IsMatch(v, @"^-?(0|[1-9][0-9]*)\.[0-9]+$") && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out double d)
            && d.ToString("R", CultureInfo.InvariantCulture) == v) return new JValue(d);
        return new JValue(v);
    }

    static string Write(JToken token)
    {
        var text = new StringWriter(CultureInfo.InvariantCulture) { NewLine = "\n" };
        using (var writer = new JsonTextWriter(text) { Formatting = Formatting.Indented, Indentation = 2 })
            token.WriteTo(writer);
        return text.ToString() + "\n";
    }
}
