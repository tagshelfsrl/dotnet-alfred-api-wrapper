using TagShelf.Alfred.ApiWrapper.Core;
using TagShelf.Alfred.ApiWrapper.Enumerations;

var environment = args.Contains("--staging") ? EnvironmentType.Staging : EnvironmentType.Production;
using var alfred = await AlfredFactory.CreateWithApiKeyFromEnvironmentAsync(environment);
Console.WriteLine(await alfred.Tagshelf.WhoAmIAsync());
