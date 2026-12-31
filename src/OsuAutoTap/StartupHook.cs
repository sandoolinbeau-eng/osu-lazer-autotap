using System;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using OsuAutoTap;

/// <summary>
/// Entry point invoked by the .NET runtime through DOTNET_STARTUP_HOOKS before osu!'s Main.
///
/// NOTE: The .NET runtime looks up the type named exactly "StartupHook" in the global namespace,
/// so this class must stay outside any namespace and must not be renamed.
///
/// IMPORTANT: Keep this class free of compile-time references to Harmony, MonoMod and osu! types.
/// The JIT resolves those references when compiling the calling method, before the assembly
/// resolving handler below has a chance to run. All work that touches those assemblies lives in
/// <see cref="Bootstrap"/>, which is called out-of-line after the resolver is installed.
/// </summary>
public static class StartupHook
{
    public static void Initialize()
    {
        string hookDirectory = AppContext.BaseDirectory;

        try
        {
            string? location = typeof(StartupHook).Assembly.Location;
            if (!string.IsNullOrEmpty(location))
                hookDirectory = Path.GetDirectoryName(location) ?? hookDirectory;
        }
        catch
        {
            // keep AppContext.BaseDirectory
        }

        try
        {
            AssemblyLoadContext.Default.Resolving += (context, name) => resolve(context, name, hookDirectory);
            Bootstrap.Run(hookDirectory);
        }
        catch (Exception e)
        {
            HookLog.TryWrite(hookDirectory, "Startup hook failed before bootstrap completed: " + e);
        }
    }

    internal static string OsuDirectory
    {
        get
        {
            string? env = Environment.GetEnvironmentVariable("OSU_AUTOTAP_OSU_DIR");
            if (!string.IsNullOrWhiteSpace(env) && Directory.Exists(env))
                return env!;

            return AppContext.BaseDirectory;
        }
    }

    private static Assembly? resolve(AssemblyLoadContext context, AssemblyName name, string hookDirectory)
    {
        try
        {
            string? simpleName = name.Name;
            if (string.IsNullOrEmpty(simpleName))
                return null;

            // 1) Dependencies shipped alongside the hook (0Harmony, MonoMod.*).
            string hookCandidate = Path.Combine(hookDirectory, simpleName + ".dll");
            if (File.Exists(hookCandidate))
                return context.LoadFromAssemblyPath(hookCandidate);

            // 2) Fallback probe of the osu! application directory for application assemblies that
            //    the host could not resolve itself. Never poach framework assemblies.
            if (simpleName == "System" || simpleName == "mscorlib" || simpleName == "netstandard"
                || simpleName.StartsWith("System.", StringComparison.Ordinal)
                || simpleName.StartsWith("Microsoft.", StringComparison.Ordinal))
            {
                return null;
            }

            string appCandidate = Path.Combine(OsuDirectory, simpleName + ".dll");
            if (File.Exists(appCandidate))
                return context.LoadFromAssemblyPath(appCandidate);
        }
        catch
        {
            // fall through to default resolution failure
        }

        return null;
    }
}
