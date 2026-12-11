namespace Kvasir.Web.Modules;

/// <summary>
/// A tool Kvasir can work with. Kvasir itself works without any: a module adds a connection in
/// Settings and, through the contracts in this folder, a place to send the brief, a way to start
/// a feature from something that exists, or a kind of context. Its code lives in folders that
/// carry its name, and nothing outside those folders names it.
/// </summary>
/// <param name="Id">A short lower-case id. It is stored with what the tool creates, so it never changes.</param>
/// <param name="Name">The tool's name as people know it. Its folders have this name.</param>
/// <param name="Words">
/// Patterns for the words that give the tool away in source code. A test fails when one of them
/// is found outside the tool's own folders.
/// </param>
/// <param name="Register">Adds the tool's services.</param>
public sealed record KvasirModule(string Id, string Name, IReadOnlyList<string> Words, Action<IServiceCollection> Register);
