using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

namespace RevitConnector.Logging
{
    public static class ConnectorLogger
    {
        private static readonly object LockObj = new object();

        private static readonly string LogFolder =
            @"C:\DataExchangeConnector\logger";

        private static readonly string LogFile =
            Path.Combine(
                LogFolder,
                $"Connector_{DateTime.Now:yyyyMMdd}.log");

        static ConnectorLogger()
        {
            if (!Directory.Exists(LogFolder))
            {
                Directory.CreateDirectory(LogFolder);
            }
        }

        public static void Info(string message,
            [CallerMemberName] string memberName = "")
        {
            Write("INFO", message, memberName);
        }

        public static void Warning(string message,
            [CallerMemberName] string memberName = "")
        {
            Write("WARNING", message, memberName);
        }

        public static void Error(string message,
            [CallerMemberName] string memberName = "")
        {
            Write("ERROR", message, memberName);
        }

        public static void Error(Exception ex,
            [CallerMemberName] string memberName = "")
        {
            Write("ERROR",
                $"{ex.Message}{Environment.NewLine}{ex.StackTrace}", memberName);
        }

        private static void Write(
            string level,
            string message,
            string memberName = "",
            string sourceFilePath = "",
            int sourceLineNumber = 0)
        {
            try
            {
                string shortFile = string.Empty;
                try { shortFile = Path.GetFileName(sourceFilePath); } catch { shortFile = sourceFilePath; }

                string line =
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] [Method:{memberName}] {message}";

                lock (LockObj)
                {
                    File.AppendAllText(
                        LogFile,
                        line + Environment.NewLine);
                }

                Debug.WriteLine(line);
            }
            catch
            {
                // Never crash connector because of logging
            }
        }
    }
}