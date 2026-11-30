using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace FastAgent
{
    internal sealed class ProcessResult
    {
        public int ExitCode;
        public string StandardOutput;
        public string StandardError;
    }

    internal static class WindowsPowerShell
    {
        public static string Path
        {
            get
            {
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                return System.IO.Path.Combine(
                    windows,
                    "System32",
                    "WindowsPowerShell",
                    "v1.0",
                    "powershell.exe");
            }
        }
    }

    internal static class ProcessRunner
    {
        public static ProcessResult Run(
            string fileName,
            string arguments,
            IDictionary<string, string> environment,
            Action<string> outputLine,
            TimeSpan timeout)
        {
            return Run(fileName, arguments, environment, outputLine, null, timeout);
        }

        public static ProcessResult Run(
            string fileName,
            string arguments,
            IDictionary<string, string> environment,
            Action<string> outputLine,
            IEnumerable<string> standardInput,
            TimeSpan timeout)
        {
            ProcessStartInfo startInfo = new ProcessStartInfo();
            startInfo.FileName = fileName;
            startInfo.Arguments = arguments;
            startInfo.UseShellExecute = false;
            startInfo.CreateNoWindow = true;
            startInfo.RedirectStandardOutput = true;
            startInfo.RedirectStandardError = true;
            startInfo.RedirectStandardInput = standardInput != null;
            startInfo.StandardOutputEncoding = Encoding.UTF8;
            startInfo.StandardErrorEncoding = Encoding.UTF8;

            if (environment != null)
            {
                foreach (KeyValuePair<string, string> pair in environment)
                {
                    startInfo.EnvironmentVariables[pair.Key] = pair.Value;
                }
            }

            using (Process process = new Process())
            {
                process.StartInfo = startInfo;
                StringBuilder output = new StringBuilder();
                StringBuilder error = new StringBuilder();

                DataReceivedEventHandler outputHandler = delegate(object sender, DataReceivedEventArgs eventArgs)
                {
                    if (eventArgs.Data == null)
                    {
                        return;
                    }
                    lock (output)
                    {
                        output.AppendLine(eventArgs.Data);
                    }
                    if (outputLine != null)
                    {
                        outputLine(eventArgs.Data);
                    }
                };
                DataReceivedEventHandler errorHandler = delegate(object sender, DataReceivedEventArgs eventArgs)
                {
                    if (eventArgs.Data == null)
                    {
                        return;
                    }
                    lock (error)
                    {
                        error.AppendLine(eventArgs.Data);
                    }
                    if (outputLine != null)
                    {
                        outputLine(eventArgs.Data);
                    }
                };

                process.OutputDataReceived += outputHandler;
                process.ErrorDataReceived += errorHandler;

                if (!process.Start())
                {
                    throw new UserFacingException("无法启动安装组件。");
                }

                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                if (standardInput != null)
                {
                    foreach (string line in standardInput)
                    {
                        process.StandardInput.WriteLine(line);
                    }
                    process.StandardInput.Close();
                }

                if (!process.WaitForExit((int)timeout.TotalMilliseconds))
                {
                    try
                    {
                        process.Kill();
                    }
                    catch
                    {
                    }
                    throw new UserFacingException("安装步骤超时，请检查网络后重试。");
                }

                process.WaitForExit();
                lock (output)
                lock (error)
                {
                    return new ProcessResult
                    {
                        ExitCode = process.ExitCode,
                        StandardOutput = output.ToString(),
                        StandardError = error.ToString()
                    };
                }
            }
        }
    }
}

