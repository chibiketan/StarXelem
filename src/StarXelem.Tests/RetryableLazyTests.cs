using StarXelem.Services;

namespace StarXelem.Tests;

public class RetryableLazyTests
{
    [Fact]
    public async Task Garde_le_resultat_mais_pas_l_echec()
    {
        var calls = 0;
        var lazy = new RetryableLazy<int>(() => ++calls == 1 ? Task.FromException<int>(new IOException("fichier occupé")) : Task.FromResult(calls));

        await Assert.ThrowsAsync<IOException>(lazy.GetAsync);
        Assert.Equal(2, await lazy.GetAsync());
        Assert.Equal(2, await lazy.GetAsync());
        Assert.Equal(2, calls);
    }
}
