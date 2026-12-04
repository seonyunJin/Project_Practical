namespace NCAI.VARCO3D.Bridge
{
    /// <summary>
    /// Entry point for a queued import (called on the main thread by
    /// VARCO3DLifecycle). The server only accepts USDZ, so every task goes to
    /// the USDZ pipeline.
    /// </summary>
    public static class VARCO3DImporter
    {
        public static void ProcessImport(ImportTask task)
        {
            if (task == null) return;
            VARCO3DUsdzImporter.Import(task);
        }
    }
}
