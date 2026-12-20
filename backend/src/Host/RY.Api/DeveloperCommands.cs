using RY.Identity;

namespace RY.Api;

internal static class DeveloperCommands
{
    public static async Task<int> RunAsync(WebApplication app, string[] args)
    {
        if (args.Length != 2 || !app.Environment.IsDevelopment() || !app.Configuration.GetValue<bool>("DevelopmentAuth:Enabled"))
            return 2;
        await using var scope = app.Services.CreateAsyncScope();
        try
        {
            string? output;
            using (var transaction = BrowserSecurity.Begin())
            {
                if (args[0] == "--create-dev-admin")
                {
                    var password = await Console.In.ReadLineAsync();
                    if (string.IsNullOrWhiteSpace(password)) return 2;
                    await IdentityModule.CreateDevAdminAsync(scope.ServiceProvider, args[1], password);
                    output = "Administrator provisioned or already present. Existing passwords are never reset.";
                }
                else if (Guid.TryParse(args[1], out var challenge))
                    output = await IdentityModule.ReadDevOtpAsync(scope.ServiceProvider, challenge);
                else return 2;
                transaction.Complete();
            }
            if (string.IsNullOrEmpty(output)) return 1;
            Console.WriteLine(output);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Local development command failed ({ex.GetType().Name}). Check migrations, configuration and input.");
            return 1;
        }
    }
}
