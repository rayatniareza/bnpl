namespace RY.Notifications.Application;

internal interface INotificationsStore
{
    Task InitializeAsync(CancellationToken token);
}
