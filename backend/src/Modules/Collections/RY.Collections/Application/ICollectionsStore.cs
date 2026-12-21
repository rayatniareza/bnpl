namespace RY.Collections.Application;

internal interface ICollectionsStore
{
    Task InitializeAsync(CancellationToken token);
}
