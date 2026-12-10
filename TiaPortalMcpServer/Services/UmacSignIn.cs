using System;
using Microsoft.Extensions.Logging;
using Siemens.Engineering;

namespace TiaPortalMcpServer.Services
{
    /// <summary>
    /// Supplies the credentials of a protected project when TIA Portal asks for them, by showing
    /// <see cref="SignInDialog"/> on this computer. Pass <see cref="Supply"/> as the UmacDelegate. The user name and
    /// password go from the window to TIA Portal only: they are not kept, logged or returned.
    /// </summary>
    public sealed class UmacSignIn
    {
        private readonly string _projectName;
        private readonly TimeSpan _timeout;
        private readonly int _maxAttempts;
        private readonly ILogger _logger;

        public UmacSignIn(string projectName, TimeSpan timeout, int maxAttempts, ILogger logger)
        {
            _projectName = projectName;
            _timeout = timeout;
            _maxAttempts = maxAttempts;
            _logger = logger;
        }

        /// <summary>
        /// How often TIA Portal asked for credentials.
        /// </summary>
        public int Requests { get; private set; }

        /// <summary>
        /// How the last sign-in window was closed, or null when TIA Portal never asked.
        /// </summary>
        public SignInOutcome? LastOutcome { get; private set; }

        /// <summary>
        /// Why the window could not be shown, when <see cref="LastOutcome"/> is <see cref="SignInOutcome.Failed"/>.
        /// </summary>
        public string LastError { get; private set; } = string.Empty;

        /// <summary>
        /// True when TIA Portal asked more often than allowed and the last request was left unanswered.
        /// </summary>
        public bool AttemptsExhausted { get; private set; }

        /// <summary>
        /// The UmacDelegate: called by TIA Portal while opening a protected project. Leaving the credentials empty makes
        /// TIA Portal refuse the open.
        /// </summary>
        public void Supply(UmacCredentials credentials)
        {
            Requests++;
            if (Requests > _maxAttempts)
            {
                AttemptsExhausted = true;
                _logger.LogWarning("TIA Portal asked for credentials of '{Project}' again after {Attempts} attempts; not asking the user again", _projectName, _maxAttempts);
                return;
            }

            _logger.LogInformation("TIA Portal asks for credentials of '{Project}'; showing the sign-in window (attempt {Attempt})", _projectName, Requests);
            using (var entry = SignInDialog.Ask(_projectName, Requests, _maxAttempts, _timeout))
            {
                LastOutcome = entry.Outcome;
                LastError = entry.Error;
                _logger.LogInformation("Sign-in window for '{Project}' closed: {Outcome}", _projectName, entry.Outcome);
                if (entry.Outcome != SignInOutcome.SignedIn || entry.Password == null)
                {
                    return;
                }

                credentials.Type = entry.GlobalUser ? UmacUserType.Global : UmacUserType.Project;
                credentials.Name = entry.UserName;
                credentials.SetPassword(entry.Password);
            }
        }
    }
}
