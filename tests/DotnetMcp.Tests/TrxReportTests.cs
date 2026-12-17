using System.Xml.Linq;

namespace DotnetMcp.Tests;

public sealed class TrxReportTests
{
    [Fact]
    public void Parse_FailedTest_ReturnsCountsAndFirstFrameWithLine()
    {
        var document = XDocument.Parse("""
            <TestRun xmlns="http://microsoft.com/schemas/VisualStudio/TeamTest/2010">
              <Results>
                <UnitTestResult testName="Ok" outcome="Passed" />
                <UnitTestResult testName="Broken" outcome="Failed">
                  <Output>
                    <ErrorInfo>
                      <Message>expected 1</Message>
                      <StackTrace>at Xunit.Assert.Equal()
               at Tests.Broken() in C:\a\Tests.cs:line 7</StackTrace>
                    </ErrorInfo>
                  </Output>
                </UnitTestResult>
              </Results>
              <ResultSummary>
                <Counters total="2" passed="1" failed="1" />
              </ResultSummary>
            </TestRun>
            """);

        var report = TrxReport.Parse(document);

        Assert.Equal((2, 1, 1), (report.Total, report.Passed, report.Failed));
        var failure = Assert.Single(report.Failures);
        Assert.Equal("Broken\nexpected 1\nat Tests.Broken() in C:\\a\\Tests.cs:line 7", failure);
    }
}
