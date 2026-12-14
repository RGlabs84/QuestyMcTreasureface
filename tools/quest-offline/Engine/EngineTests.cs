// The quest engine's offline checks, run from tools/quest-offline/Program.cs. Came from VALtimaOnline,
// tools/VALtima.Quests.Tests/Program.cs.
// Changed: the engine is the BUILT QuestMod.dll (the old harness compiled the sources); each old test method is marked
// [Case] and is found by that mark, so the list of what runs is the tests themselves; each case is one line of the verdict
// and fails when it checked nothing. The old "nomad" group (ten cases that load and play the 286 community quests) is not
// here: nothing of its author's enters this repository until the owner says the author's leave is given.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace QuestMod.Offline.Engine
{
    [AttributeUsage(AttributeTargets.Method)]
    internal sealed class CaseAttribute : Attribute { }

    internal static class EngineTests
    {
        // Each group, its old name, and how many cases it must hold: a case that goes missing fails the run.
        private static readonly (string Name, Type Tests, int Cases)[] Groups =
        {
            ("reader", typeof(LoaderTests), 16),
            ("validator", typeof(ValidatorTests), 10),
            ("rules", typeof(RulesTests), 22),
            ("server", typeof(ServerTests), 7),
            ("store", typeof(StateTests), 8),
            ("wire", typeof(NetTests), 3),
            ("documents", typeof(ApiTests), 5)
        };

        private static List<MethodInfo> CasesOf(Type type) =>
            type.GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
                .Where(m => m.GetCustomAttribute<CaseAttribute>() != null)
                .OrderBy(m => m.MetadataToken)
                .ToList();

        internal static void Run(Action<bool, string, string, string> check)
        {
            var unlisted = typeof(EngineTests).Assembly.GetTypes()
                .Where(t => t.Namespace == typeof(EngineTests).Namespace && CasesOf(t).Count > 0 && Groups.All(g => g.Tests != t))
                .Select(t => t.Name).ToList();
            check(unlisted.Count == 0, "E0", "every class of engine cases is one of the groups", unlisted.Count == 0 ? $"{Groups.Length} groups" : "not listed: " + string.Join(", ", unlisted));

            int number = 0;
            foreach (var group in Groups)
            {
                number++;
                List<MethodInfo> cases = CasesOf(group.Tests);
                int groupStart = T.Passed + T.Failed, groupFailed = T.Failed, caseNumber = 0;
                foreach (MethodInfo method in cases)
                {
                    caseNumber++;
                    int ran = T.Passed + T.Failed, failed = T.Failed;
                    try
                    {
                        method.Invoke(null, null);
                    }
                    catch (TargetInvocationException e)
                    {
                        Exception inner = e.InnerException ?? e;
                        T.Check(false, $"{group.Name}.{method.Name} threw {inner.GetType().Name}: {inner.Message}\n{inner.StackTrace}");
                    }
                    ran = T.Passed + T.Failed - ran;
                    failed = T.Failed - failed;
                    check(ran > 0 && failed == 0, $"E{number}.{caseNumber}", $"{group.Name}: {method.Name}", $"{ran - failed} of {ran} checks");
                }
                int total = T.Passed + T.Failed - groupStart;
                check(cases.Count == group.Cases && total > 0, $"E{number}", $"the {group.Name} group ran whole",
                    $"{cases.Count} of {group.Cases} cases, {total - (T.Failed - groupFailed)} of {total} checks");
            }
            T.CleanUp();
            Console.WriteLine($"==== ENGINE: {T.Passed} of {T.Passed + T.Failed} checks passed");
        }
    }
}
