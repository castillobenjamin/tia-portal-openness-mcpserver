using System;
using TiaPortalMcpServer.Services;
using Xunit;

namespace TiaPortalMcpServer.Tests
{
    [Trait("Category", "Unit")]
    public class SignInDialogTests
    {
        [Theory]
        [InlineData(180.0, "Closes in 3:00")]
        [InlineData(179.2, "Closes in 3:00")]
        [InlineData(61.0, "Closes in 1:01")]
        [InlineData(0.4, "Closes in 0:01")]
        [InlineData(0.0, "Closes in 0:00")]
        [InlineData(-5.0, "Closes in 0:00")]
        public void FormatRemaining_rounds_up_to_whole_seconds(double seconds, string expected)
        {
            Assert.Equal(expected, SignInDialog.FormatRemaining(TimeSpan.FromSeconds(seconds)));
        }

        [Fact]
        public void SignInEntry_dispose_clears_the_password()
        {
            var password = new System.Security.SecureString();
            password.AppendChar('x');
            var entry = new SignInEntry { Outcome = SignInOutcome.SignedIn, Password = password };

            entry.Dispose();

            Assert.Null(entry.Password);
            Assert.Throws<ObjectDisposedException>(() => password.AppendChar('y'));
        }
    }
}
