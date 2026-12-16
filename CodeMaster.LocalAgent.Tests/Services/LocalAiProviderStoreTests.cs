using CodeMaster.Agent.Contracts;
using CodeMaster.LocalAgent.Models;
using CodeMaster.LocalAgent.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;

namespace CodeMaster.LocalAgent.Tests.Services;

public class LocalAiProviderStoreTests
{
    private const string Server = "https://codemaster.example.com";
    private const long ProviderId = 2077646988983275500;

    [Fact]
    public async Task SaveAsync_encrypts_api_key_and_scopes_provider_to_server()
    {
        var root = Path.Combine(CodeMasterTestPaths.Root, "CodeMaster.LocalAgent.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var store = CreateStore(root);

            await store.SaveAsync("https://codemaster.example.com/", new SaveLocalAiProviderRequest
            {
                ProviderId = ProviderId,
                ProviderType = AiProviderTypes.OpenAiCompatible,
                BaseUrl = "http://127.0.0.1:11434/v1",
                ModelName = "qwen3-coder",
                ApiKey = "local-secret",
                ExtraHeadersJson = "{\"X-Test\":\"1\"}"
            });

            var settings = await store.GetAsync("https://codemaster.example.com", ProviderId);
            Assert.Equal(AiProviderTypes.OpenAiCompatible, settings.ProviderType);
            Assert.Equal("http://127.0.0.1:11434/v1", settings.BaseUrl);
            Assert.Equal("qwen3-coder", settings.ModelName);
            Assert.Equal("local-secret", settings.ApiKey);
            Assert.Equal("{\"X-Test\":\"1\"}", settings.ExtraHeadersJson);

            var persisted = await File.ReadAllTextAsync(Path.Combine(root, "ai-providers.json"));
            Assert.DoesNotContain("local-secret", persisted, StringComparison.Ordinal);
            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                store.GetAsync("https://another.example.com", ProviderId));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Capability_verdict_is_kept_until_the_connection_changes()
    {
        var root = Path.Combine(CodeMasterTestPaths.Root, "CodeMaster.LocalAgent.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var store = CreateStore(root);
            await store.SaveAsync(Server, new SaveLocalAiProviderRequest
            {
                ProviderId = ProviderId,
                ProviderType = AiProviderTypes.OpenAiCompatible,
                BaseUrl = "http://127.0.0.1:11434/v1",
                ModelName = "qwen3-coder",
                ApiKey = "local-secret"
            });

            // Never tested means "assume supported": demanding a test first would break every
            // existing local configuration.
            Assert.Null((await store.GetAsync(Server, ProviderId)).SupportsTools);

            await store.SaveCapabilityAsync(Server, ProviderId, supportsTools: true);
            Assert.True((await store.GetAsync(Server, ProviderId)).SupportsTools);

            // Saving the same connection again is not a change, so the verdict survives.
            await store.SaveAsync(Server, new SaveLocalAiProviderRequest
            {
                ProviderId = ProviderId,
                ProviderType = AiProviderTypes.OpenAiCompatible,
                BaseUrl = "http://127.0.0.1:11434/v1",
                ModelName = "qwen3-coder"
            });
            Assert.True((await store.GetAsync(Server, ProviderId)).SupportsTools);

            // A different model is a different connection: the old verdict no longer applies.
            await store.SaveAsync(Server, new SaveLocalAiProviderRequest
            {
                ProviderId = ProviderId,
                ProviderType = AiProviderTypes.OpenAiCompatible,
                BaseUrl = "http://127.0.0.1:11434/v1",
                ModelName = "qwen3-max"
            });
            Assert.Null((await store.GetAsync(Server, ProviderId)).SupportsTools);

            // A failed test is recorded as such, so plan creation asks the user to fix the model.
            await store.SaveCapabilityAsync(Server, ProviderId, supportsTools: false);
            Assert.False((await store.GetAsync(Server, ProviderId)).SupportsTools);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task Capability_verdict_for_an_unknown_provider_is_rejected()
    {
        var root = Path.Combine(CodeMasterTestPaths.Root, "CodeMaster.LocalAgent.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            var store = CreateStore(root);

            await Assert.ThrowsAsync<KeyNotFoundException>(() =>
                store.SaveCapabilityAsync(Server, 999, supportsTools: true));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    private static LocalAiProviderStore CreateStore(string root) => new(
        new LocalMetadataStore(Options.Create(new LocalAgentOptions { MetadataRoot = root })),
        DataProtectionProvider.Create(Path.Combine(root, "keys")));
}
