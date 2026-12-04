using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using UnityEngine;

namespace NCAI.VARCO3D.Bridge
{
    /// <summary>Why the last Connect could not bind the port.</summary>
    public enum PortConflict
    {
        None = 0,
        /// <summary>Another VARCO3D bridge answers /status (another Unity Editor is connected).</summary>
        OtherBridge = 1,
        /// <summary>Something holds the port but does not answer — e.g., a leaked socket.</summary>
        Unresponsive = 2,
    }

    /// <summary>
    /// TCP-based HTTP server running on a background thread.
    /// Handles /status, /import, and OPTIONS endpoints.
    /// Downloads assets and enqueues them for main-thread processing.
    /// </summary>
    public static class VARCO3DServer
    {
        // Lifecycle state. _stateLock serializes Start / Stop (main thread)
        // against the bind step of RunServer (server thread), so a Stop that
        // arrives while the server is still starting can never miss the
        // listener. See Stop() for why that matters.
        private static readonly object _stateLock = new object();
        private static Thread _serverThread;   // guarded by _stateLock
        private static TcpListener _listener;  // guarded by _stateLock
        private static volatile int _generation; // written under _stateLock; bumped per Start
        private static volatile bool _shouldStop;
        private static volatile bool _isRunning;
        private static int _port;

        private static readonly Queue<ImportTask> _importQueue = new Queue<ImportTask>();
        private static readonly object _queueLock = new object();

        // Why the last Start() could not bind. Cleared on the next Start().
        // Read by the window to explain why Connect did not take effect.
        private static volatile PortConflict _portConflict;

        public static bool IsRunning => _isRunning;
        public static int Port => _port;
        public static PortConflict LastPortConflict => _portConflict;

        // ----------------------------------------------------------------
        // Public API
        // ----------------------------------------------------------------

        public static void Start(int port = VARCO3DConstants.DefaultPort)
        {
            lock (_stateLock)
            {
                // Running or still starting — a second thread would race the first.
                if (_serverThread != null && _serverThread.IsAlive) return;

                _port = port;
                _shouldStop = false;
                _portConflict = PortConflict.None;
                int generation = ++_generation;

                _serverThread = new Thread(() => RunServer(port, generation))
                {
                    IsBackground = true,
                    Name = "VARCO3DServer"
                };
                _serverThread.Start();
            }
        }

        /// <summary>
        /// Stop the server. Safe to call in any state (stopped, starting, running).
        /// The listening socket is closed here, on the calling thread: a socket left
        /// open across a domain reload would hold the port until Unity restarts.
        /// </summary>
        public static void Stop(bool blocking = false)
        {
            Thread thread;
            lock (_stateLock)
            {
                _shouldStop = true;
                CloseListenerLocked();
                thread = _serverThread;
                _serverThread = null;
            }

            // The listener is already closed, so a Join timeout (e.g., a long
            // download in progress) can no longer leak the port.
            if (blocking)
                thread?.Join(3000);
        }

        public static ImportTask DequeueImport()
        {
            lock (_queueLock)
            {
                return _importQueue.Count > 0 ? _importQueue.Dequeue() : null;
            }
        }

        // ----------------------------------------------------------------
        // Server loop (background thread)
        // ----------------------------------------------------------------

        private static void RunServer(int port, int generation)
        {
            TcpListener listener = null;
            bool bound = false;
            try
            {
                lock (_stateLock)
                {
                    // Stop() (or a newer Start) got here first — do not bind.
                    if (_shouldStop || generation != _generation) return;

                    // Loopback only: requests come from the browser on this machine.
                    listener = new TcpListener(IPAddress.Loopback, port);
                    ConfigureAddressReuse(listener);
                    listener.Start();
                    bound = true;
                    _listener = listener;
                    _isRunning = true;
                }

                Debug.Log($"{VARCO3DConstants.LogPrefix} Listening on port {port}");

                // Stop() closes the listener directly; the loop only checks _shouldStop.
                while (!_shouldStop && generation == _generation)
                {
                    if (listener.Pending())
                    {
                        TcpClient client = listener.AcceptTcpClient();
                        try
                        {
                            using (NetworkStream stream = client.GetStream())
                            {
                                stream.ReadTimeout = 5000;
                                ProcessClientRequest(stream);
                            }
                        }
                        catch (IOException)
                        {
                            // Browser may open connections for preflight or close
                            // before sending data — safe to ignore silently.
                        }
                        catch (Exception e)
                        {
                            Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Client error: {e.Message}");
                        }
                        finally
                        {
                            client.Close();
                        }
                    }
                    else
                    {
                        Thread.Sleep(100);
                    }
                }
            }
            catch (SocketException e) when (!bound && e.SocketErrorCode == SocketError.AddressAlreadyInUse)
            {
                // Bind failed: something already listens on the port.
                PortConflict conflict = ProbeExistingListener(port);
                _portConflict = conflict;
                // Warning, not error: an expected, user-recoverable state (the
                // window shows the same message); nothing is broken.
                if (conflict == PortConflict.OtherBridge)
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Port {port} is already used by another VARCO3D " +
                                   "bridge (VARCO3D connected in another Unity Editor). Disconnect it there, " +
                                   "then connect here again.");
                else
                    Debug.LogWarning($"{VARCO3DConstants.LogPrefix} Port {port} is held by a socket that does not " +
                                   "respond — most likely left open by an earlier session of this or another " +
                                   "Unity Editor. Restart that Unity Editor to release the port " +
                                   $"(find it with: netstat -ano | findstr :{port}).");
            }
            catch (Exception e) when ((_shouldStop || generation != _generation) &&
                                      (e is SocketException || e is ObjectDisposedException))
            {
                // Stop() closed the listener under us — normal shutdown.
            }
            catch (Exception e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Server error: {e.Message}");
            }
            finally
            {
                lock (_stateLock)
                {
                    if (ReferenceEquals(_listener, listener)) _listener = null;
                    // A stale thread (Join timed out) must not flip the state of
                    // a newer server started after it.
                    if (generation == _generation) _isRunning = false;
                }
                try { listener?.Stop(); } catch { }
                if (bound)
                    Debug.Log($"{VARCO3DConstants.LogPrefix} Server stopped");
            }
        }

        /// <summary>Caller holds _stateLock.</summary>
        private static void CloseListenerLocked()
        {
            try { _listener?.Stop(); } catch { }
            _listener = null;
        }

        /// <summary>
        /// After a failed bind, tell a live bridge (answers GET /status) from a
        /// socket that does not respond. Runs on the server thread; short timeout.
        /// </summary>
        private static PortConflict ProbeExistingListener(int port)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create($"http://127.0.0.1:{port}/status");
                request.Timeout = 1500;
                request.ReadWriteTimeout = 1500;
                request.Proxy = null;
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream()))
                {
                    string body = reader.ReadToEnd();
                    return body.Contains("\"dcc\"") ? PortConflict.OtherBridge : PortConflict.Unresponsive;
                }
            }
            catch
            {
                return PortConflict.Unresponsive;
            }
        }

        /// <summary>
        /// Make a second listener on the same port fail instead of sharing it.
        /// Windows: SO_REUSEADDR would allow binding a port that is already being
        /// listened on, so SO_EXCLUSIVEADDRUSE is used instead.
        /// macOS / Linux: SO_REUSEADDR only allows reusing TIME_WAIT addresses and
        /// keeps quick reconnects working.
        /// Must be called before TcpListener.Start().
        /// </summary>
        private static void ConfigureAddressReuse(TcpListener listener)
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                listener.ExclusiveAddressUse = true;
            else
                listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        }

        // ----------------------------------------------------------------
        // HTTP request processing
        // ----------------------------------------------------------------

        private static void ProcessClientRequest(NetworkStream stream)
        {
            byte[] buffer = new byte[16384];
            int bytesRead = stream.Read(buffer, 0, buffer.Length);
            if (bytesRead == 0) return;

            string request = Encoding.UTF8.GetString(buffer, 0, bytesRead);
            string[] lines = request.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0) return;

            // Parse request line: "METHOD /path HTTP/1.1"
            string[] requestLine = lines[0].Split(' ');
            if (requestLine.Length < 2) return;

            string method = requestLine[0].ToUpper();
            string path = requestLine[1];
            string origin = GetHeaderValue(lines, "Origin");

            if (method == "OPTIONS")
            {
                HandleOptions(stream, origin);
            }
            else if (method == "GET" && path == "/status")
            {
                HandleStatus(stream, origin);
            }
            else if (method == "POST" && path == "/import")
            {
                HandleImport(stream, request, origin);
            }
            else
            {
                SendNotFound(stream, origin);
            }
        }

        // ----------------------------------------------------------------
        // Route handlers
        // ----------------------------------------------------------------

        private static void HandleStatus(NetworkStream stream, string origin)
        {
            var response = new StatusResponse
            {
                version = Application.unityVersion
            };
            SendHttpResponse(stream, 200, "OK", JsonUtility.ToJson(response), origin);
        }

        private static void HandleImport(NetworkStream stream, string request, string origin)
        {
            try
            {
                // Find JSON body
                int bodyStart = request.IndexOf('{');
                if (bodyStart < 0)
                {
                    SendError(stream, "Missing JSON body", 400, "Bad Request", origin);
                    return;
                }

                string jsonBody = request.Substring(bodyStart);
                ImportRequest data = JsonUtility.FromJson<ImportRequest>(jsonBody);

                if (string.IsNullOrEmpty(data.url))
                {
                    SendError(stream, "Missing 'url' field", 400, "Bad Request", origin);
                    return;
                }

                if (string.IsNullOrEmpty(data.name))
                    data.name = "varco3d_asset";

                // Only USDZ is supported; reject anything else before downloading.
                if (!IsUsdzUrl(data.url))
                {
                    SendError(stream, "Unsupported asset format: only .usdz URLs are supported", 400, "Bad Request", origin);
                    return;
                }

                string downloadPath = DownloadFile(data.url);

                // A USDZ is an uncompressed ZIP archive: PK\x03\x04 signature.
                if (!ValidateZipMagic(downloadPath))
                {
                    File.Delete(downloadPath);
                    SendError(stream, "Downloaded file is not a valid USDZ", 400, "Bad Request", origin);
                    return;
                }

                // Enqueue for main thread processing
                lock (_queueLock)
                {
                    _importQueue.Enqueue(new ImportTask
                    {
                        FilePath = downloadPath,
                        AssetName = data.name,
                    });
                }

                Debug.Log($"{VARCO3DConstants.LogPrefix} Queued import: {data.name}");

                // "fmt" stays in the response for clients that read it.
                var response = new ImportQueuedResponse { status = "queued", name = data.name, fmt = "usdz" };
                SendHttpResponse(stream, 200, "OK", JsonUtility.ToJson(response), origin);
            }
            catch (WebException e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Download failed: {e.Message}");
                SendError(stream, $"Download failed: {e.Message}", 500, "Internal Server Error", origin);
            }
            catch (Exception e)
            {
                Debug.LogError($"{VARCO3DConstants.LogPrefix} Import error: {e.Message}");
                SendError(stream, e.Message, 500, "Internal Server Error", origin);
            }
        }

        private static void HandleOptions(NetworkStream stream, string origin)
        {
            SendHttpResponse(stream, 200, "OK", "", origin);
        }

        private static void SendNotFound(NetworkStream stream, string origin)
        {
            var response = new ErrorResponse { status = "error", message = "Not found" };
            SendHttpResponse(stream, 404, "Not Found", JsonUtility.ToJson(response), origin);
        }

        private static void SendError(NetworkStream stream, string message,
            int statusCode = 500, string statusText = "Internal Server Error", string origin = "")
        {
            var response = new ErrorResponse { status = "error", message = message };
            SendHttpResponse(stream, statusCode, statusText, JsonUtility.ToJson(response), origin);
        }

        // ----------------------------------------------------------------
        // HTTP helpers
        // ----------------------------------------------------------------

        private static void SendHttpResponse(NetworkStream stream, int statusCode,
            string statusText, string jsonBody, string origin)
        {
            string allowedOrigin = GetAllowedOrigin(origin);

            var sb = new StringBuilder();
            sb.Append($"HTTP/1.1 {statusCode} {statusText}\r\n");
            sb.Append($"Access-Control-Allow-Origin: {allowedOrigin}\r\n");
            sb.Append("Access-Control-Allow-Methods: GET, POST, OPTIONS\r\n");
            sb.Append("Access-Control-Allow-Headers: Content-Type\r\n");
            sb.Append("Access-Control-Allow-Private-Network: true\r\n");
            sb.Append("Access-Control-Max-Age: 86400\r\n");
            sb.Append("Connection: close\r\n");

            if (!string.IsNullOrEmpty(jsonBody))
            {
                byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
                sb.Append("Content-Type: application/json; charset=utf-8\r\n");
                sb.Append($"Content-Length: {bodyBytes.Length}\r\n");
                sb.Append("\r\n");

                byte[] headerBytes = Encoding.UTF8.GetBytes(sb.ToString());
                stream.Write(headerBytes, 0, headerBytes.Length);
                stream.Write(bodyBytes, 0, bodyBytes.Length);
            }
            else
            {
                sb.Append("Content-Length: 0\r\n");
                sb.Append("\r\n");

                byte[] headerBytes = Encoding.UTF8.GetBytes(sb.ToString());
                stream.Write(headerBytes, 0, headerBytes.Length);
            }
        }

        private static string GetAllowedOrigin(string origin)
        {
            if (!string.IsNullOrEmpty(origin) && origin.StartsWith("http://localhost"))
                return origin;

            return "*";
        }

        private static string GetHeaderValue(string[] lines, string headerName)
        {
            string prefix = headerName + ":";
            foreach (string line in lines)
            {
                if (line.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    return line.Substring(prefix.Length).Trim();
            }
            return "";
        }

        // ----------------------------------------------------------------
        // Download & validation
        // ----------------------------------------------------------------

        private static string DownloadFile(string url)
        {
            string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string guid = Guid.NewGuid().ToString("N").Substring(0, 8);
            string fileName = $"varco3d_{timestamp}_{guid}.usdz";
            string dirPath = Path.Combine(Path.GetTempPath(), "VARCO3D");
            Directory.CreateDirectory(dirPath);
            string filePath = Path.Combine(dirPath, fileName);

            using (WebClient client = new WebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "VARCO3D-Unity/1.0";
                client.DownloadFile(url, filePath);
            }

            return filePath;
        }

        /// <summary>True when the URL path ends in .usdz (query string ignored).</summary>
        private static bool IsUsdzUrl(string url)
        {
            try
            {
                return new Uri(url).AbsolutePath.EndsWith(".usdz", StringComparison.OrdinalIgnoreCase);
            }
            catch (UriFormatException)
            {
                return false;
            }
        }

        private static bool ValidateZipMagic(string filePath)
        {
            byte[] header = new byte[4];
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read))
            {
                if (fs.Read(header, 0, 4) < 4) return false;
            }
            // ZIP magic: PK\x03\x04
            return header[0] == 0x50 && header[1] == 0x4B &&
                   header[2] == 0x03 && header[3] == 0x04;
        }
    }
}
