using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Reflection;
using System.Text;
using System.Threading;
using Microsoft.Win32;

namespace FastAgent
{
    internal static class SiteLoginBrowser
    {
        public static string SignInUrl()
        {
            return ErisedConnection.SignInUrl +
                "?from=launcher&t=" +
                Uri.EscapeDataString(Guid.NewGuid().ToString());
        }

        public static bool Open()
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = SignInUrl(),
                    UseShellExecute = true
                });
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    internal static class LauncherAuthURL
    {
        public static bool TryParse(string value, out string key, out string origin)
        {
            key = "";
            origin = "";
            if (String.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            Uri uri;
            if (!Uri.TryCreate(value.Trim().Trim('"'), UriKind.Absolute, out uri))
            {
                return false;
            }
            string scheme = uri.Scheme == null ? "" : uri.Scheme.ToLowerInvariant();
            if (scheme != ErisedConnection.LauncherScheme &&
                scheme != ErisedConnection.LegacyLauncherScheme)
            {
                return false;
            }

            string query = uri.Query ?? "";
            if (query.StartsWith("?", StringComparison.Ordinal))
            {
                query = query.Substring(1);
            }
            string incomingKey = "";
            string incomingOrigin = "";
            string[] parts = query.Split('&');
            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                int equals = part.IndexOf('=');
                string name = equals < 0 ? part : part.Substring(0, equals);
                string raw = equals < 0 ? "" : part.Substring(equals + 1);
                string decoded = Uri.UnescapeDataString(raw.Replace('+', ' '));
                if (String.Equals(name, "key", StringComparison.OrdinalIgnoreCase))
                {
                    incomingKey = decoded;
                }
                else if (String.Equals(name, "origin", StringComparison.OrdinalIgnoreCase))
                {
                    incomingOrigin = decoded;
                }
            }

            incomingKey = ErisedRelayApi.AsSecret(incomingKey);
            if (!SecretStore.IsPlausibleRelayKey(incomingKey))
            {
                return false;
            }
            key = incomingKey;
            origin = incomingOrigin == null ? "" : incomingOrigin.Trim();
            return true;
        }
    }

    internal static class LauncherProtocol
    {
        public static string ExtractUrl(string[] args)
        {
            if (args == null)
            {
                return null;
            }
            for (int i = 0; i < args.Length; i++)
            {
                string argument = args[i];
                if (String.IsNullOrWhiteSpace(argument))
                {
                    continue;
                }
                string trimmed = argument.Trim().Trim('"');
                if (LooksLikeAuth(trimmed))
                {
                    return trimmed;
                }
            }
            return null;
        }

        public static bool LooksLikeAuth(string value)
        {
            if (String.IsNullOrWhiteSpace(value))
            {
                return false;
            }
            string lowered = value.Trim().Trim('"').ToLowerInvariant();
            return lowered.StartsWith(
                    ErisedConnection.LauncherScheme + ":",
                    StringComparison.Ordinal) ||
                lowered.StartsWith(
                    ErisedConnection.LegacyLauncherScheme + ":",
                    StringComparison.Ordinal);
        }

        public static void Register()
        {
            string exePath = Assembly.GetExecutingAssembly().Location;
            if (String.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
            {
                return;
            }
            RegisterScheme(ErisedConnection.LauncherScheme, exePath);
            RegisterScheme(ErisedConnection.LegacyLauncherScheme, exePath);
        }

        public static void Unregister()
        {
            TryDeleteScheme(ErisedConnection.LauncherScheme);
            TryDeleteScheme(ErisedConnection.LegacyLauncherScheme);
        }

        private static void RegisterScheme(string scheme, string exePath)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(
                @"Software\Classes\" + scheme))
            {
                if (key == null)
                {
                    return;
                }
                key.SetValue("", "URL:" + ErisedConnection.ProductName);
                key.SetValue("URL Protocol", "");
                using (RegistryKey icon = key.CreateSubKey("DefaultIcon"))
                {
                    if (icon != null)
                    {
                        icon.SetValue("", exePath + ",0");
                    }
                }
                using (RegistryKey command = key.CreateSubKey(@"shell\open\command"))
                {
                    if (command != null)
                    {
                        command.SetValue("", "\"" + exePath + "\" \"%1\"");
                    }
                }
            }
        }

        private static void TryDeleteScheme(string scheme)
        {
            try
            {
                Registry.CurrentUser.DeleteSubKeyTree(
                    @"Software\Classes\" + scheme,
                    false);
            }
            catch
            {
            }
        }
    }

    internal static class LauncherIpc
    {
        public const string MutexName = "Rivo.Launcher.Desktop.SingleInstance";
        private const string PipeName = "RivoLauncherAuthPipe";
        private static readonly object Gate = new object();
        private static Action<string> handler;
        private static string pending;
        private static bool listening;

        public static void Subscribe(Action<string> next)
        {
            string replay = null;
            lock (Gate)
            {
                handler = next;
                replay = pending;
                pending = null;
            }
            if (replay != null)
            {
                next(replay);
            }
        }

        public static void Unsubscribe(Action<string> next)
        {
            lock (Gate)
            {
                if (handler == next)
                {
                    handler = null;
                }
            }
        }

        public static void Publish(string url)
        {
            Action<string> current;
            lock (Gate)
            {
                current = handler;
                if (current == null)
                {
                    pending = url;
                    return;
                }
            }
            current(url);
        }

        public static bool Forward(string url)
        {
            try
            {
                using (NamedPipeClientStream client = new NamedPipeClientStream(
                    ".",
                    PipeName,
                    PipeDirection.Out))
                {
                    client.Connect(2000);
                    byte[] payload = Encoding.UTF8.GetBytes(url ?? "");
                    client.Write(payload, 0, payload.Length);
                    client.Flush();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static void StartServer()
        {
            lock (Gate)
            {
                if (listening)
                {
                    return;
                }
                listening = true;
            }
            Thread thread = new Thread(ListenLoop);
            thread.IsBackground = true;
            thread.Name = "Rivo Launcher Auth";
            thread.Start();
        }

        private static void ListenLoop()
        {
            while (true)
            {
                try
                {
                    using (NamedPipeServerStream server = new NamedPipeServerStream(
                        PipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.None))
                    {
                        server.WaitForConnection();
                        using (MemoryStream buffer = new MemoryStream())
                        {
                            byte[] chunk = new byte[1024];
                            int read;
                            while ((read = server.Read(chunk, 0, chunk.Length)) > 0)
                            {
                                buffer.Write(chunk, 0, read);
                                if (buffer.Length > 8192)
                                {
                                    break;
                                }
                            }
                            string url = Encoding.UTF8.GetString(buffer.ToArray());
                            if (!String.IsNullOrWhiteSpace(url))
                            {
                                Publish(url.Trim());
                            }
                        }
                    }
                }
                catch
                {
                    Thread.Sleep(250);
                }
            }
        }
    }
}
