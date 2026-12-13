using Justice.Contracts;
using Justice.Web.Workflow;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace Justice.Tests;

[TestClass]
public sealed class PureRulesTests
{
    [TestMethod]
    public void PausesAreExcludedAndTheFiveSixControlExampleIsExact()
    {
        var start = new DateTimeOffset(2026, 11, 5, 9, 0, 0, TimeSpan.Zero);
        var first = new WorkTask { Intervals = [new() { Start = start, End = start.AddHours(1) }, new() { Start = start.AddHours(1.5), End = start.AddHours(2.5) }] };
        var second = new WorkTask { Intervals = [new() { Start = start, End = start.AddHours(3) }] };
        var a = WorkflowRules.ClosedTicks(first) / (decimal)TimeSpan.TicksPerHour;
        var b = WorkflowRules.ClosedTicks(second) / (decimal)TimeSpan.TicksPerHour;
        Assert.AreEqual(5m, a + b);
        Assert.AreEqual(6m, a * 1.5m + b);
    }
    [TestMethod]
    public void ReviewAndAcceptedStatesRejectTimerChanges()
    {
        foreach (var status in new[] { WorkStatus.InReview, WorkStatus.Accepted })
        {
            var e = Assert.ThrowsException<JusticeException>(() => WorkTaskState.For(status).Track(TimerState.Idle, TimerAction.Start));
            Assert.AreEqual(409, e.StatusCode);
        }
    }
    [TestMethod]
    public void ReworkKeepsItsStatusWhenTimeRestarts()
    {
        Assert.AreEqual(WorkStatus.ChangesRequested, WorkTaskState.For(WorkStatus.ChangesRequested).Track(TimerState.Finished, TimerAction.Start));
    }
    [TestMethod]
    public void ReturnDoesNotAllowAnEmptyCommentAtTheServiceValidationBoundary()
    {
        var e = Assert.ThrowsException<JusticeException>(() => WorkflowRules.RequiredText("   ", "comment", "Комментарий", 2000));
        Assert.AreEqual(400, e.StatusCode);
    }
    [TestMethod]
    public void ReportLinksMustBeAbsoluteHttpOrHttps()
    {
        Assert.AreEqual("https://example.test/result", WorkflowRules.OptionalLink(" https://example.test/result "));
        foreach (var value in new[] { "/result", "ftp://example.test/x", "javascript:alert(1)" })
            Assert.ThrowsException<JusticeException>(() => WorkflowRules.OptionalLink(value));
    }
}
