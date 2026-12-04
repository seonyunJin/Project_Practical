using System;
using UnityEditor;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>
    /// Editor-wide lifecycle wiring for the bridge, independent of any window:
    ///   1. Pump the server's import queue on the main thread every editor tick
    ///      (AssetDatabase / scene changes must run on the main thread).
    ///   2. Stop the server on domain reload and Editor quit so the port is
    ///      released.
    ///   3. Restore the connection after a domain reload (Play mode, script
    ///      recompile) when the user had connected. The intent is kept in
    ///      SessionState and changed only by SetConnected.
    /// </summary>
    [InitializeOnLoad]
    internal static class VARCO3DLifecycle
    {
        static VARCO3DLifecycle()
        {
            EditorApplication.update += PumpImportQueue;
            AssemblyReloadEvents.beforeAssemblyReload += StopServer;
            EditorApplication.quitting += StopServer;
            // Last line of defence: if a reload ever skips beforeAssemblyReload,
            // still close the socket before this domain is discarded.
            AppDomain.CurrentDomain.DomainUnload += (_, __) => VARCO3DServer.Stop();

            // If the user had Connect on before the reload, restore it. Deferred
            // to delayCall so the Editor is fully settled before we bind the
            // TCP socket — starting straight from the static ctor occasionally
            // races with other [InitializeOnLoad] initializers.
            if (SessionState.GetBool(VARCO3DConstants.AutoConnectSessionKey, false))
                EditorApplication.delayCall += AutoStartIfNeeded;
        }

        /// <summary>
        /// Single entry point for user-initiated Connect / Disconnect (currently
        /// the VARCO3D window only). Any future UI must call this too, so every
        /// entry point records the same session intent and the Play-mode
        /// auto-reconnect behaves identically.
        ///
        /// Lifecycle-driven stops (domain reload, Editor quit) must NOT go
        /// through here: they call StopServer, which leaves the intent intact
        /// so the server comes back after the reload.
        /// </summary>
        internal static void SetConnected(bool connected)
        {
            // Start / Stop handle every state themselves (Start is a no-op while
            // running or starting; Stop also stops a server that is still binding).
            if (connected)
                VARCO3DServer.Start(VARCO3DConstants.DefaultPort);
            else
                VARCO3DServer.Stop(blocking: true);

            // true  → lifecycle re-starts the server after the next domain reload.
            // false → user explicitly disconnected; stay off across reloads.
            SessionState.SetBool(VARCO3DConstants.AutoConnectSessionKey, connected);
        }

        private static void AutoStartIfNeeded()
        {
            if (!VARCO3DServer.IsRunning &&
                SessionState.GetBool(VARCO3DConstants.AutoConnectSessionKey, false))
            {
                VARCO3DServer.Start(VARCO3DConstants.DefaultPort);
            }
        }

        /// <summary>
        /// Drain one queued import per tick. Cheap when the queue is empty
        /// (single lock + count check) so leaving this registered while the
        /// server is idle costs effectively nothing.
        /// </summary>
        private static void PumpImportQueue()
        {
            ImportTask task = VARCO3DServer.DequeueImport();
            if (task != null)
                VARCO3DImporter.ProcessImport(task);
        }

        /// <summary>Always stops, even while the server is still starting.</summary>
        private static void StopServer() => VARCO3DServer.Stop(blocking: true);
    }
}
