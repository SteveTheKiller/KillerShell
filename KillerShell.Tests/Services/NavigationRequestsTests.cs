using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class NavigationRequestsTests
    {
        [Fact]
        public void ABackgroundRefreshDoesNotInvalidateAnEarlierSignIn()
        {
            var requests = new NavigationRequests();
            var waitingForSignIn = requests.Begin(() => true);
            var refresh = requests.Begin(() => true, backgroundRefresh: true);

            Assert.True(refresh());
            Assert.True(waitingForSignIn());
        }

        [Fact]
        public void ANewRequestInvalidatesAnEarlierSignInOnTheSameTab()
        {
            var requests = new NavigationRequests();
            var waitingForSignIn = requests.Begin(() => true);
            var newerNavigation = requests.Begin(() => true);

            Assert.False(waitingForSignIn());
            Assert.True(newerNavigation());
        }
    }
}
