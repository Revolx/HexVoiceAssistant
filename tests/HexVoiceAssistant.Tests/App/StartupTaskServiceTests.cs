using HexVoiceAssistant;
using Windows.ApplicationModel;
using Xunit;

namespace HexVoiceAssistant.Tests;

/// <summary>
/// 0.58 Store Start with Windows: pure mapping/classification for the packaged StartupTask plus the service
/// contract around enable/disable/read failures. The real WinRT startup task is exercised separately by the
/// packaged-mode UI harness and a dev MSIX smoke test; these tests use a fake backend and never touch Windows.
/// </summary>
public class StartupTaskServiceTests
{
    [Fact]
    public void MapWindowsState_MapsEveryWindowsStartupTaskState()
    {
        Assert.Equal(StartupRegistrationState.Enabled, StartupTaskService.MapWindowsState(StartupTaskState.Enabled));
        Assert.Equal(StartupRegistrationState.EnabledByPolicy, StartupTaskService.MapWindowsState(StartupTaskState.EnabledByPolicy));
        Assert.Equal(StartupRegistrationState.Disabled, StartupTaskService.MapWindowsState(StartupTaskState.Disabled));
        Assert.Equal(StartupRegistrationState.DisabledByUser, StartupTaskService.MapWindowsState(StartupTaskState.DisabledByUser));
        Assert.Equal(StartupRegistrationState.DisabledByPolicy, StartupTaskService.MapWindowsState(StartupTaskState.DisabledByPolicy));
        Assert.True(StartupTaskService.IsEnabledState(StartupRegistrationState.Enabled));
        Assert.True(StartupTaskService.IsEnabledState(StartupRegistrationState.EnabledByPolicy));
        Assert.False(StartupTaskService.IsEnabledState(StartupRegistrationState.Disabled));
        Assert.False(StartupTaskService.IsEnabledState(StartupRegistrationState.DisabledByUser));
        Assert.False(StartupTaskService.IsEnabledState(StartupRegistrationState.DisabledByPolicy));
        Assert.False(StartupTaskService.IsEnabledState(StartupRegistrationState.Unavailable));
    }

    [Theory]
    [InlineData(StartupRegistrationState.Enabled, true)]
    [InlineData(StartupRegistrationState.EnabledByPolicy, true)]
    public void Classify_Enable_SucceedsWhenWindowsReportsEnabled(StartupRegistrationState state, bool expectedEnabled)
    {
        var result = StartupTaskService.Classify(state, requestedEnabled: true);
        Assert.True(result.Succeeded);
        Assert.Equal(expectedEnabled, result.IsEnabled);
        Assert.Null(result.Message);
    }

    [Theory]
    [InlineData(StartupRegistrationState.Disabled)]
    [InlineData(StartupRegistrationState.DisabledByUser)]
    [InlineData(StartupRegistrationState.DisabledByPolicy)]
    [InlineData(StartupRegistrationState.Unavailable)]
    public void Classify_Enable_RefusesWhenWindowsReportsOff(StartupRegistrationState state)
    {
        var result = StartupTaskService.Classify(state, requestedEnabled: true);
        Assert.False(result.Succeeded);
        Assert.False(result.IsEnabled);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [Fact]
    public void FailureMessages_TellTheUserHowToRecoverFromDisabledByUserAndPolicy()
    {
        var disabledByUser = StartupTaskService.FailureMessage(StartupRegistrationState.DisabledByUser, requestedEnabled: true);
        Assert.Contains("Settings → Apps → Startup", disabledByUser);
        Assert.Contains("Hex Voice Assistant", disabledByUser);
        var disabledByPolicy = StartupTaskService.FailureMessage(StartupRegistrationState.DisabledByPolicy, requestedEnabled: true);
        Assert.Contains("policy", disabledByPolicy);
        var enabledByPolicy = StartupTaskService.FailureMessage(StartupRegistrationState.EnabledByPolicy, requestedEnabled: false);
        Assert.Contains("policy", enabledByPolicy);
    }

    [Theory]
    [InlineData(StartupRegistrationState.Disabled)]
    [InlineData(StartupRegistrationState.DisabledByUser)]
    [InlineData(StartupRegistrationState.DisabledByPolicy)]
    public void Classify_Disable_SucceedsWhenWindowsReportsOff(StartupRegistrationState state)
    {
        var result = StartupTaskService.Classify(state, requestedEnabled: false);
        Assert.True(result.Succeeded);
        Assert.False(result.IsEnabled);
        Assert.Null(result.Message);
    }

    [Fact]
    public void Classify_Disable_RefusesWhenWindowsStillReportsEnabled()
    {
        var normal = StartupTaskService.Classify(StartupRegistrationState.Enabled, requestedEnabled: false);
        Assert.False(normal.Succeeded);
        Assert.True(normal.IsEnabled);
        Assert.Contains("could not turn off", normal.Message);
        var policy = StartupTaskService.Classify(StartupRegistrationState.EnabledByPolicy, requestedEnabled: false);
        Assert.False(policy.Succeeded);
        Assert.True(policy.IsEnabled);
        Assert.Contains("policy", policy.Message);
    }

    [Fact]
    public async Task SetEnabled_DisabledToEnabled_UsesRequestEnableAndReportsActualState()
    {
        var backend = new FakeBackend(StartupRegistrationState.Disabled);
        var service = new StartupTaskService(backend);

        var result = await service.SetEnabledAsync(true);

        Assert.Equal(1, backend.EnableRequests);
        Assert.True(result.Succeeded);
        Assert.True(result.IsEnabled);
        Assert.Equal(StartupRegistrationState.Enabled, result.State);
        Assert.Equal(StartupRegistrationState.Enabled, backend.State);
    }

    [Fact]
    public async Task SetEnabled_DisabledByUser_DoesNotFakeSuccessAndKeepsWindowsState()
    {
        var backend = new FakeBackend(StartupRegistrationState.DisabledByUser);
        var service = new StartupTaskService(backend);

        var result = await service.SetEnabledAsync(true);

        Assert.False(result.Succeeded);
        Assert.False(result.IsEnabled);
        Assert.Equal(StartupRegistrationState.DisabledByUser, result.State);
        Assert.Contains("Settings → Apps → Startup", result.Message);
        Assert.Equal(StartupRegistrationState.DisabledByUser, backend.State);
    }

    [Fact]
    public async Task SetEnabled_EnabledToDisabled_DisablesAndReadsBack()
    {
        var backend = new FakeBackend(StartupRegistrationState.Enabled);
        var service = new StartupTaskService(backend);

        var result = await service.SetEnabledAsync(false);

        Assert.Equal(1, backend.DisableRequests);
        Assert.True(result.Succeeded);
        Assert.False(result.IsEnabled);
        Assert.Equal(StartupRegistrationState.Disabled, backend.State);
    }

    [Fact]
    public async Task SetEnabled_EnabledByPolicy_RefusesToDisable()
    {
        var backend = new FakeBackend(StartupRegistrationState.EnabledByPolicy);
        var service = new StartupTaskService(backend);

        var result = await service.SetEnabledAsync(false);

        Assert.False(result.Succeeded);
        Assert.True(result.IsEnabled);
        Assert.Equal(StartupRegistrationState.EnabledByPolicy, backend.State);
        Assert.Contains("policy", result.Message);
    }

    [Fact]
    public async Task ReadState_BackendThrows_ReturnsUnavailableWithoutThrowing()
    {
        var service = new StartupTaskService(new ThrowingBackend());
        Assert.Equal(StartupRegistrationState.Unavailable, await service.ReadStateAsync());
        var change = await service.SetEnabledAsync(true);
        Assert.False(change.Succeeded);
        Assert.Equal(StartupRegistrationState.Unavailable, change.State);
        Assert.Contains("could not turn on", change.Message);
    }

    private sealed class FakeBackend : IStartupTaskBackend
    {
        public FakeBackend(StartupRegistrationState state) => State = state;
        public StartupRegistrationState State { get; private set; }
        public int EnableRequests { get; private set; }
        public int DisableRequests { get; private set; }
        public Task<StartupRegistrationState> GetStateAsync(CancellationToken cancellationToken) => Task.FromResult(State);
        public Task<StartupRegistrationState> SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            if (enabled)
            {
                EnableRequests++;
                if (State == StartupRegistrationState.Disabled) State = StartupRegistrationState.Enabled;
            }
            else
            {
                DisableRequests++;
                if (State == StartupRegistrationState.Enabled) State = StartupRegistrationState.Disabled;
            }
            return Task.FromResult(State);
        }
    }

    private sealed class ThrowingBackend : IStartupTaskBackend
    {
        public Task<StartupRegistrationState> GetStateAsync(CancellationToken cancellationToken) =>
            Task.FromException<StartupRegistrationState>(new InvalidOperationException("no package identity"));
        public Task<StartupRegistrationState> SetEnabledAsync(bool enabled, CancellationToken cancellationToken) =>
            Task.FromException<StartupRegistrationState>(new InvalidOperationException("no package identity"));
    }
}
