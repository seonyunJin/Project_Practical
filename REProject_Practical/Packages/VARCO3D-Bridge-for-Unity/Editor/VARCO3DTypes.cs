using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>
    /// Shared data types and constants for the VARCO3D plugin.
    /// </summary>
    public static class VARCO3DConstants
    {
        public const int DefaultPort = 5326;
        public const string LogPrefix = "[VARCO3D]";
        public const string ImportFolder = "Assets/VARCO3DImports";

        // SessionState key for "user has toggled Connect on". Used by the
        // lifecycle to re-start the server after a domain reload (Play mode
        // enter/exit, script recompile, package install). SessionState scope
        // matches the desired UX: persists across reloads, resets on Editor
        // restart — Connect remains opt-in per Unity session.
        public const string AutoConnectSessionKey = "NCAI.VARCO3D.Bridge.AutoConnect";

        // External links opened from the VARCO3D window.
        public const string WebUrl = "https://3d.varco.ai/";
        public const string GuideUrl = "https://3d.varco.ai/resources/user-guide/varco-3d-bridge-for-unity";
    }

    public enum RenderPipelineType
    {
        BuiltIn,
        URP,
        HDRP,
        Unsupported
    }

    /// <summary>
    /// Active render pipeline detection, shared by the USDZ importer, the
    /// import options and the VARCO3D window.
    /// Matches on the asset type name so the package needs no URP / HDRP
    /// assembly reference.
    /// </summary>
    public static class VARCO3DRenderPipeline
    {
        public static RenderPipelineType Detect()
        {
            if (GraphicsSettings.currentRenderPipeline == null)
                return RenderPipelineType.BuiltIn;

            string pipelineName = GraphicsSettings.currentRenderPipeline.GetType().Name;

            if (pipelineName.Contains("UniversalRenderPipelineAsset"))
                return RenderPipelineType.URP;
            if (pipelineName.Contains("HDRenderPipelineAsset"))
                return RenderPipelineType.HDRP;

            return RenderPipelineType.Unsupported;
        }
    }

    /// <summary>HTTP POST /import request body.</summary>
    [Serializable]
    public class ImportRequest
    {
        public string url;
        public string name;
    }

    /// <summary>Thread-safe queue item passed from server thread to main thread.
    /// FilePath points to the downloaded .usdz.</summary>
    public class ImportTask
    {
        public string FilePath;
        public string AssetName;
    }

    /// <summary>HTTP GET /status response.</summary>
    [Serializable]
    public class StatusResponse
    {
        public string dcc = "unity";
        public string version;
        public string status = "running";
    }

    /// <summary>HTTP POST /import response.</summary>
    [Serializable]
    public class ImportQueuedResponse
    {
        public string status;
        public string name;
        public string fmt;
    }

    /// <summary>HTTP error response.</summary>
    [Serializable]
    public class ErrorResponse
    {
        public string status;
        public string message;
    }
}
