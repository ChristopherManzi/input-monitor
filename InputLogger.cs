using System.Globalization;
using System.IO;
using System.Text;

namespace InputMonitor;

/// <summary>
/// Writes captured input to a TSV file. Only created on an explicit user action;
/// while a logger exists, a recording is running. Mouse movement is deliberately
/// NOT logged (it would flood the file).
/// </summary>
internal sealed class InputLogger : IDisposable
{
    private readonly StreamWriter _writer;

    public string Path { get; }
    public int Count { get; private set; }

    public InputLogger(string path)
    {
        Path = path;

        // Append if the file exists – never overwrite silently.
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read);
        _writer = new StreamWriter(stream, new UTF8Encoding(true)) { AutoFlush = true };

        _writer.WriteLine($"# Input recording started {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        _writer.WriteLine("Time\tKind\tInput\tTechnical\tDevice\tNote");
    }

    public void Write(InputEvent e)
    {
        _writer.WriteLine(string.Join('\t',
            e.Timestamp.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture),
            e.Kind,
            Clean(e.Label),
            Clean(e.Technical),
            Clean(e.Device.Line),
            Clean(e.Hint)));
        Count++;
    }

    /// <summary>Strip tabs and line breaks so the TSV format stays intact.</summary>
    private static string Clean(string value) =>
        value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

    public void Dispose()
    {
        try
        {
            _writer.WriteLine($"# Recording stopped {DateTime.Now:yyyy-MM-dd HH:mm:ss} – {Count} events");
            _writer.Dispose();
        }
        catch (IOException)
        {
            // Drive removed etc. – don't fail on shutdown.
        }
    }
}
