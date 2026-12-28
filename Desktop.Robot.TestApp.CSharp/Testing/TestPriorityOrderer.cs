using Xunit.Abstractions;
using Xunit.Sdk;

namespace RobotTestApp.Testing;

// The original F# mouse test list relied on Expecto running tests in declared order:
// earlier tests leave the cursor positioned over the window, which later tests assume.
// xUnit doesn't guarantee method execution order by default, so tests that need the
// original order are annotated with [TestPriority] and the class opts in via
// [TestCaseOrderer(TestPriorityOrderer.TypeName, TestPriorityOrderer.AssemblyName)].
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class TestPriorityAttribute : Attribute
{
    public int Priority { get; }
    public TestPriorityAttribute(int priority) => Priority = priority;
}

public sealed class TestPriorityOrderer : ITestCaseOrderer
{
    public const string TypeName = "RobotTestApp.Testing.TestPriorityOrderer";
    public const string AssemblyName = "Desktop.Robot.TestApp.CSharp";

    public IEnumerable<TTestCase> OrderTestCases<TTestCase>(IEnumerable<TTestCase> testCases)
        where TTestCase : ITestCase
    {
        var byPriority = new SortedDictionary<int, List<TTestCase>>();

        foreach (var testCase in testCases)
        {
            var priority = 0;
            foreach (var attributeInfo in testCase.TestMethod.Method
                         .GetCustomAttributes(typeof(TestPriorityAttribute).AssemblyQualifiedName))
                priority = attributeInfo.GetNamedArgument<int>(nameof(TestPriorityAttribute.Priority));

            if (!byPriority.TryGetValue(priority, out var list))
                byPriority[priority] = list = new List<TTestCase>();
            list.Add(testCase);
        }

        foreach (var list in byPriority.Values)
        {
            list.Sort((x, y) => string.CompareOrdinal(x.TestMethod.Method.Name, y.TestMethod.Method.Name));
            foreach (var testCase in list)
                yield return testCase;
        }
    }
}
