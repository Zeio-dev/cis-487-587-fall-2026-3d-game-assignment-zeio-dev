using System;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Web builds only: hides log messages about engine features that WebGL can never have, so the browser console
/// only shows real problems. Everything else is passed through unchanged.
///
/// Filtered:
///  - URP's "Shader 'Hidden/Universal Render Pipeline/Edge Adaptive Spatial Upsampling' is not supported ..."
///    URP builds its FSR upscaling pass on every platform at startup. The FSR shader needs shader model 4.5 and
///    WebGL 2 is 3.5, so it can never load in a browser; the game doesn't use FSR (render scale 1), and only that one
///    pass is skipped - the rest of post-processing runs normally.
/// </summary>
public static class WebPlatformLogFilter
{
    static readonly string[] Ignored =
    {
        "Edge Adaptive Spatial Upsampling",
    };

#if UNITY_WEBGL && !UNITY_EDITOR
    // before the render pipeline is created (that's when URP logs it)
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Install()
    {
        if (!(Debug.unityLogger.logHandler is Filter))
            Debug.unityLogger.logHandler = new Filter(Debug.unityLogger.logHandler);
    }
#endif

    class Filter : ILogHandler
    {
        readonly ILogHandler inner;
        public Filter(ILogHandler inner) { this.inner = inner; }

        public void LogFormat(LogType logType, Object context, string format, params object[] args)
        {
            if (logType == LogType.Warning)
            {
                string message = args != null && args.Length > 0 ? SafeFormat(format, args) : format;
                foreach (var s in Ignored)
                    if (message != null && message.Contains(s)) return;
            }
            inner.LogFormat(logType, context, format, args);
        }

        public void LogException(Exception exception, Object context) => inner.LogException(exception, context);

        static string SafeFormat(string format, object[] args)
        {
            try { return string.Format(format, args); } catch (FormatException) { return format; }
        }
    }
}
