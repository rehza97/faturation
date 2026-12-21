using System;
using System.Threading.Tasks;
using Facturation.Platform.Logging;

namespace Facturation.Platform.Reporting;

/// <summary>
/// Hooks the .NET "nobody caught this" events so no error disappears silently. The WPF screen-thread hook lives in the App
/// project (it needs WPF). A crash is written to disk BEFORE the process dies, and uploaded the next time the program runs.
/// </summary>
public static class GlobalErrorHandlers
{
    /// <summary>Starts reporting uncaught exceptions on any thread and un-awaited task failures.</summary>
    public static void Install(ErrorReporter reporter, ILog log)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
            {
                reporter.Report(exception, "crash");
            }
            else
            {
                log.Error("Unhandled non-exception object: " + args.ExceptionObject);
            }
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            reporter.Report(args.Exception, "service");
            args.SetObserved();
        };
    }
}
