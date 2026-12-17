using System.Net;
using ETEK.DeploymentManagement.Application.Sys;
using ETEK.DeploymentManagement.Infrastructure.Configuration;
using Xunit;

namespace ETEK.DeploymentManagement.IntegrationTests;

public class DotEnvTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("etek-dotenv-").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { /* temp */ } }

    [Fact]
    public void Parser_handles_comments_quotes_export_and_equals_inside_values()
    {
        var pairs = DotEnv.Parse([
            "# comment", "", "SysIntegration__Username=tuan.x", "export SysIntegration__Password=\"p=a ss#1\"",
            "QUOTED='single'", "  SPACED  =  v  ", "NOEQUALS", "=novalue", "BAD KEY=x",
        ]).ToDictionary(p => p.Key, p => p.Value);
        Assert.Equal("tuan.x", pairs["SysIntegration__Username"]);
        Assert.Equal("p=a ss#1", pairs["SysIntegration__Password"]);
        Assert.Equal("single", pairs["QUOTED"]);
        Assert.Equal("v", pairs["SPACED"]);
        Assert.Equal(4, pairs.Count);
    }

    [Fact]
    public void The_nearest_env_file_in_a_parent_directory_maps_double_underscores_to_configuration_keys()
    {
        File.WriteAllText(Path.Combine(_dir, ".env"), "SysIntegration__Username=from-file\nETEK_TEST_DOTENV_UNSET_7731=x\n");
        var child = Directory.CreateDirectory(Path.Combine(_dir, "src", "api")).FullName;
        var (path, values) = DotEnv.ForConfiguration("Development", child);
        Assert.Equal(Path.Combine(_dir, ".env"), path);
        Assert.Equal("from-file", values["SysIntegration:Username"]);
    }

    [Fact]
    public void A_real_environment_variable_wins_over_the_file()
    {
        const string key = "ETEK_TEST_DOTENV_PRECEDENCE_5540";
        File.WriteAllText(Path.Combine(_dir, ".env"), key + "=from-file\n");
        Environment.SetEnvironmentVariable(key, "from-env");
        try { Assert.False(DotEnv.ForConfiguration("Development", _dir).Values.ContainsKey(key)); }
        finally { Environment.SetEnvironmentVariable(key, null); }
    }

    [Fact]
    public void The_Testing_environment_never_reads_a_developers_env_file()
    {
        File.WriteAllText(Path.Combine(_dir, ".env"), "SysIntegration__Password=real-secret\n");
        var (path, values) = DotEnv.ForConfiguration("Testing", _dir);
        Assert.Null(path);
        Assert.Empty(values);
    }
}

public class TokenErrorReasonTests
{
    [Fact]
    public async Task An_expired_password_is_named_in_the_sync_error_without_echoing_the_description()
    {
        var h = new ClientHarness();
        h.Handler.Routes["/token"] = _ => FakeSysHandler.Json($$"""{"error":"password_expired","error_description":"Mật khẩu đã hết hạn {{Fake.Password}}"}""", HttpStatusCode.BadRequest);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal(SysIntegrationException.AuthFailed, ex.Code);
        Assert.Contains("password_expired", ex.Message);
        Assert.Contains("SysIntegration__Password", ex.Message);
        Assert.DoesNotContain(Fake.Password, ex.ToString());
        Assert.DoesNotContain("Mật khẩu", ex.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, 1)]
    [InlineData(HttpStatusCode.Unauthorized, 1)]
    [InlineData(HttpStatusCode.TooManyRequests, 6)]
    [InlineData(HttpStatusCode.ServiceUnavailable, 6)]
    public async Task A_refused_sign_in_is_never_repeated_so_the_account_is_not_locked(HttpStatusCode status, int tokenCalls)
    {
        var h = new ClientHarness();
        var calls = 0;
        h.Handler.Routes["/token"] = _ => { calls++; return FakeSysHandler.Json("""{"error":"invalid_grant"}""", status); };
        for (var i = 0; i < 6; i++)
        {
            var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
            Assert.Equal(SysIntegrationException.AuthFailed, ex.Code);
        }
        Assert.Equal(tokenCalls, calls);
    }

    [Theory]
    [InlineData("""{"error":"Bad Code With Spaces"}""")]
    [InlineData("""{"error":"a_very_long_code_that_is_definitely_longer_than_forty_chars"}""")]
    [InlineData("not json")]
    public async Task Unexpected_error_bodies_give_only_the_HTTP_status(string body)
    {
        var h = new ClientHarness();
        h.Handler.Routes["/token"] = _ => FakeSysHandler.Json(body, HttpStatusCode.BadRequest);
        var ex = await Assert.ThrowsAsync<SysIntegrationException>(() => h.Client.SearchProjectsAsync(1, default));
        Assert.Equal("SYS token request failed with HTTP 400.", ex.Message);
    }
}
