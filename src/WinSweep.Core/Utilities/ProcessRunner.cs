using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace WinSweep.Core.Utilities;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut, bool Canceled)
{
    public string CombinedOutput => string.IsNullOrWhiteSpace(StdErr) ? StdOut : (StdOut + Environment.NewLine + StdErr).Trim();
}

public static class ProcessRunner
{
    private static readonly Encoding ConsoleEncoding = ResolveConsoleEncoding();

    private static Encoding ResolveConsoleEncoding()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
        }
        catch
        {
            return Encoding.UTF8;
        }
    }

    public static ProcessResult Run(string fileName, string arguments, int timeoutMs, CancellationToken ct, Action<string>? onOutput = null)
    {
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var gate = new object();
        bool timedOut = false;
        bool canceled = false;

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = ConsoleEncoding,
                StandardErrorEncoding = ConsoleEncoding
            };

            using var process = new Process { StartInfo = psi };
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (gate) stdout.AppendLine(e.Data);
                if (onOutput != null)
                {
                    try { onOutput(e.Data); } catch { }
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data == null) return;
                lock (gate) stderr.AppendLine(e.Data);
                if (onOutput != null)
                {
                    try { onOutput(e.Data); } catch { }
                }
            };

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            var sw = Stopwatch.StartNew();
            while (!process.WaitForExit(100))
            {
                if (ct.IsCancellationRequested)
                {
                    canceled = true;
                    Kill(process);
                    break;
                }
                if (sw.ElapsedMilliseconds > timeoutMs)
                {
                    timedOut = true;
                    Kill(process);
                    break;
                }
            }

            try { process.WaitForExit(); } catch { }

            string outText, errText;
            lock (gate)
            {
                outText = stdout.ToString().Trim();
                errText = stderr.ToString().Trim();
            }

            int exitCode;
            try { exitCode = process.HasExited ? process.ExitCode : -1; }
            catch { exitCode = -1; }
            return new ProcessResult(exitCode, outText, errText, timedOut, canceled);
        }
        catch (Exception ex)
        {
            return new ProcessResult(-1, "", ex.Message, false, false);
        }
    }

    private static void Kill(Process process)
    {
        try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
        catch { }
    }
}
