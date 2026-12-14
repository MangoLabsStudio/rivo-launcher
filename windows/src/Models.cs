using System;
using System.Collections.Generic;

namespace FastAgent
{
    internal enum StepState
    {
        Pending,
        Running,
        Completed,
        Skipped,
        Warning,
        Failed
    }

    internal enum SetupOperation
    {
        InstallOrUpdate,
        ConfigureOnly,
        Onboard
    }

    internal enum ConnectionKind
    {
        ErisedAI,
        DeepSeekOfficial,
        CustomRelay
    }

    internal sealed class InstallRequest
    {
        public string ApiKey;
        public string LauncherApiKey;
        public string LauncherRelayBaseUrl;
        public string LauncherRelayModel;
        public bool InstallChatGpt;
        public bool InstallClaudeCode;
        public bool InstallWorkBuddy;
        public bool InstallOpenCode;
        public bool InstallT3;
        public bool UseCustomRelay;
        public string RelayBaseUrl;
        public string RelayModel;
        public string ClaudeModel;
        public ConnectionKind ConnectionKind;
        public SetupOperation Operation;
    }

    internal sealed class InstallUpdate
    {
        public string StepId;
        public StepState State;
        public string Detail;
        public int OverallPercent = -1;
        public string LogLine;
    }

    internal sealed class InstalledTools
    {
        public string ChatGptVersion;
        public string ChatGptLocation;
        public string ClaudePath;
        public string ClaudeVersion;
        public string ConnectionLabel;
        public SetupOperation Operation;
        public readonly List<string> Warnings = new List<string>();
    }

    internal sealed class ConnectionProfile
    {
        public int ConnectionVersion;
        public bool UseCustomRelay;
        public string RelayBaseUrl;
        public string RelayModel;
        public string ClaudeModel;
        public ConnectionKind ConnectionKind;
    }

    internal sealed class LauncherCredentials
    {
        public string ApiKey;
        public string RelayBaseUrl;
        public string RelayModel;
        public string ClaudeModel;
    }

    internal sealed class UserFacingException : Exception
    {
        public UserFacingException(string message)
            : base(message)
        {
        }

        public UserFacingException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}

