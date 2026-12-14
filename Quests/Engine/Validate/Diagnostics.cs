// Came from VALtimaOnline, Quests/Core/Validate/Diagnostics.cs.
// Changed: namespace, and comments that named YamlDotNet and the old test project.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace QuestMod.Quests.Engine
{
    // THE WORDS THE QUEST LOADER USES TO SAY WHAT IS WRONG. Every problem in a quest file is one Diagnostic that names the file, the line
    // and the column, and the quest it belongs to when there is one, so an author can go straight to it. An error switches the quest
    // off (Validator); a warning never switches anything off. Pure C#, compiled into the plugin and tested by tools/quest-offline/Engine.
    internal enum Severity
    {
        Info,
        Warning,
        Error
    }

    internal sealed class Diagnostic
    {
        internal Severity Severity;
        internal string File;
        internal int Line;
        internal int Column;
        internal string QuestId;
        internal string Message;

        /// <summary>An error that only says this build cannot run something YET (a kind not switched on). The quest is still switched off;
        /// the server logs it as a warning, because it is a known limit of this version and not a fault in the file.</summary>
        internal bool NotYet;

        public override string ToString()
        {
            var sb = new StringBuilder();
            sb.Append(Severity == Severity.Error ? "error" : Severity == Severity.Warning ? "warning" : "info");
            sb.Append(": ");
            if (!string.IsNullOrEmpty(File))
            {
                sb.Append(File);
                if (Line > 0) sb.Append('(').Append(Line.ToString(CultureInfo.InvariantCulture)).Append(',').Append(Column.ToString(CultureInfo.InvariantCulture)).Append(')');
                sb.Append(": ");
            }
            if (!string.IsNullOrEmpty(QuestId)) sb.Append('[').Append(QuestId).Append("] ");
            sb.Append(Message);
            return sb.ToString();
        }
    }

    // A place in a quest file. Lines and columns are 1-based, as an editor shows them.
    internal struct SourcePos
    {
        internal string File;
        internal int Line;
        internal int Column;

        internal SourcePos(string file, int line, int column)
        {
            File = file;
            Line = line;
            Column = column;
        }

        internal bool IsKnown => !string.IsNullOrEmpty(File);

        public override string ToString() => Line > 0 ? $"{File}({Line},{Column})" : File ?? "";
    }

    internal sealed class DiagnosticList
    {
        private readonly List<Diagnostic> _items = new List<Diagnostic>();

        internal IReadOnlyList<Diagnostic> Items => _items;
        internal int Errors { get; private set; }
        internal int Warnings { get; private set; }

        internal void Add(Severity severity, SourcePos pos, string questId, string message)
        {
            _items.Add(new Diagnostic { Severity = severity, File = pos.File, Line = pos.Line, Column = pos.Column, QuestId = questId, Message = message });
            if (severity == Severity.Error) Errors++;
            else if (severity == Severity.Warning) Warnings++;
        }

        internal void Error(SourcePos pos, string questId, string message) => Add(Severity.Error, pos, questId, message);
        internal void Warn(SourcePos pos, string questId, string message) => Add(Severity.Warning, pos, questId, message);
        internal void Info(SourcePos pos, string questId, string message) => Add(Severity.Info, pos, questId, message);

        internal void AddRange(DiagnosticList other)
        {
            foreach (Diagnostic d in other._items) Add(d.Severity, new SourcePos(d.File, d.Line, d.Column), d.QuestId, d.Message);
        }

        // Every message of one quest, for `vq why` and for the reload summary.
        internal List<Diagnostic> For(string questId)
        {
            var list = new List<Diagnostic>();
            foreach (Diagnostic d in _items)
                if (string.Equals(d.QuestId, questId, StringComparison.Ordinal)) list.Add(d);
            return list;
        }

        internal bool HasErrorFor(string questId)
        {
            foreach (Diagnostic d in _items)
                if (d.Severity == Severity.Error && string.Equals(d.QuestId, questId, StringComparison.Ordinal)) return true;
            return false;
        }
    }
}
