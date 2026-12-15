using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace ComplianceWatch.Tests;

/// <summary>HOM scenarios of backend/apps/home/app.md for Today and My work; the briefing, roadmap and calendar ones are in WatchTests.</summary>
public sealed class HomeTests(TestApp app)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTime.UtcNow, "Europe/Stockholm"));

    [Fact]
    public async Task HOM_S1_today_answers_with_its_panels_and_needs_roadmap_read()
    {
        var owner = await app.Person("owner");
        var home = await owner.Get("/api/v1/home");
        Assert.Equal(Today.ToString("yyyy-MM-dd"), home.GetProperty("date").GetString());
        Assert.Equal(JsonValueKind.Array, home.GetProperty("comingUp").ValueKind);
        Assert.True(home.TryGetProperty("roadmapCount", out _));

        var nobody = await app.Person();
        var refused = await nobody.Client.GetAsync("/api/v1/home", Ct);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        Assert.Equal("roadmap.read", (await refused.Json()).GetProperty("requiredPermission").GetString());
    }

    [Fact]
    public async Task HOM_S7_my_work_lists_the_entry_I_own_with_its_review_date()
    {
        var owner = await app.Person("owner");
        var obligation = await app.Obligation($"Banks keep a register {Guid.NewGuid():N}");
        await app.Entry(obligation, owner.Id, Today.AddDays(10));
        var work = await owner.Get("/api/v1/me/work");
        var item = Assert.Single(work.GetProperty("items").EnumerateArray(), i => i.GetProperty("subject").GetProperty("obligationId").GetString() == obligation.ToString());
        Assert.Equal("Know your customer", item.GetProperty("subject").GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await owner.Client.GetAsync("/api/v1/me/work?scope=everyone", Ct)).StatusCode);
    }

    [Fact]
    public async Task HOM_S10_my_work_applies_the_register_read_permission_to_rows_and_counts()
    {
        var person = await app.Person(await app.Role("roadmap.read", "library.read"));
        var obligation = await app.Obligation($"Banks keep a register {Guid.NewGuid():N}");
        await app.Entry(obligation, person.Id, Today.AddDays(10));
        var work = await person.Get("/api/v1/me/work");
        Assert.DoesNotContain(work.GetProperty("items").EnumerateArray(), i => i.GetProperty("subject").GetProperty("obligationId").GetString() == obligation.ToString());
        Assert.Contains("tenant_obligation", work.GetProperty("permissionLimited").EnumerateArray().Select(p => p.GetString()));
    }
}
