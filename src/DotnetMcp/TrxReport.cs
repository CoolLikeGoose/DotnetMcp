using System.Xml.Linq;

namespace DotnetMcp;

public sealed record TrxReport(int Total, int Passed, int Failed, IReadOnlyList<string> Failures)
{
    private static readonly XNamespace Ns = "http://microsoft.com/schemas/VisualStudio/TeamTest/2010";

    public static TrxReport Parse(XDocument document)
    {
        var counters = document.Descendants(Ns + "Counters").FirstOrDefault();
        int Count(string name) => (int?)counters?.Attribute(name) ?? 0;

        var failures = document.Descendants(Ns + "UnitTestResult")
            .Where(r => (string?)r.Attribute("outcome") == "Failed")
            .Select(Describe)
            .ToList();

        return new TrxReport(Count("total"), Count("passed"), Count("failed"), failures);
    }

    private static string Describe(XElement result)
    {
        var error = result.Element(Ns + "Output")?.Element(Ns + "ErrorInfo");
        var message = (string?)error?.Element(Ns + "Message") ?? "";
        if (message.Length > 1000) message = message[..1000] + "...";

        // the first frame with a line number points at the failing code
        var frame = ((string?)error?.Element(Ns + "StackTrace"))?
            .Split('\n')
            .FirstOrDefault(l => l.Contains(":line "))?
            .Trim();

        return $"{(string?)result.Attribute("testName")}\n{message}\n{frame}".TrimEnd();
    }
}
