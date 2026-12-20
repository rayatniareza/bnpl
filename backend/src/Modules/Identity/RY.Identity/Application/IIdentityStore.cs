namespace RY.Identity.Application;

internal interface IIdentityStore
{
    Task InitializeAsync(CancellationToken cancellationToken);
}
