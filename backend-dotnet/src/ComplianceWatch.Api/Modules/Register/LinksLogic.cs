using ComplianceWatch.Data;
using ComplianceWatch.Data.Entities;
using ComplianceWatch.Platform.Audit;
using ComplianceWatch.Platform.Auth;
using ComplianceWatch.Platform.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ComplianceWatch.Modules.Register;

/// <summary>
/// The bank's own policies, procedures, controls, processes and systems linked to an
/// obligation (REG-05). An item is picked from the bank's list or created by the link's own
/// call. A link is removed by stamping it, never deleted; a URL is stored, never fetched.
/// </summary>
public sealed class LinksLogic(AppDb db, Caller caller, Auditor auditor, RegisterReading reading, EntryLogic entries, TimeProvider clock)
{
    public const string ItemCreated = "register.internal_item_created";
    public const string LinkAdded = "register.internal_link_added";
    public const string LinkRemoved = "register.internal_link_removed";

    public async Task<RegisterInternalLinkPage> List(Guid obligationId, (int, int) page, CancellationToken ct)
    {
        await reading.Heading(obligationId, ct);
        return await Page(obligationId, page, ct);
    }

    public async Task<RegisterInternalLinkPage> Page(Guid obligationId, (int Limit, int Offset) page, CancellationToken ct)
    {
        var live = db.InternalLinks.Where(l => l.TenantObligation.ObligationId == obligationId && l.RemovedAt == null);
        var rows = await live.Include(l => l.InternalItem).Include(l => l.CreatedBy).OrderBy(l => l.CreatedAt).ThenBy(l => l.Id)
            .Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var kinds = await reading.Vocab("link_kind", rows.Select(l => l.InternalItem!.KindId), ct);
        return new RegisterInternalLinkPage([.. rows.Select(l => Out(l, kinds))], await live.CountAsync(ct));
    }

    private static RegisterInternalLink Out(InternalLink link, Dictionary<Guid, VocabRef> kinds)
    {
        var item = link.InternalItem ?? throw Problems.NotFound("That link has no item.");
        return new RegisterInternalLink(link.Id, kinds[item.KindId], link.Label, EntryLogic.NullIfEmpty(link.Url), EntryLogic.NullIfEmpty(link.ExternalRef),
            EntryLogic.NullIfEmpty(item.ExternalSystem), item.Id, RegisterReading.Person(link.CreatedBy)!, link.CreatedAt);
    }

    public async Task<RegisterInternalItemPage> Items(string? q, (int Limit, int Offset) page, CancellationToken ct)
    {
        EntryLogic.Text(q, "q", 300);
        var active = db.InternalItems.Where(i => i.Active);
        if (!string.IsNullOrEmpty(q))
        {
            var pattern = $"%{q.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal)}%";
            active = active.Where(i => EF.Functions.ILike(i.Name, pattern) || EF.Functions.ILike(i.Reference, pattern));
        }
        var rows = await active.OrderBy(i => i.Name).ThenBy(i => i.Id).Skip(page.Offset).Take(page.Limit).ToListAsync(ct);
        var kinds = await reading.Vocab("link_kind", rows.Select(i => i.KindId), ct);
        return new RegisterInternalItemPage([.. rows.Select(i => new RegisterInternalItem(i.Id, kinds[i.KindId], i.Name, EntryLogic.NullIfEmpty(i.Reference)))],
            await active.CountAsync(ct));
    }

    private static ProblemException AlreadyLinked() => new(409, "already_linked", "That item is already linked to this obligation.");

    public async Task<RegisterInternalLink> Add(Guid obligationId, RegisterInternalLinkBody body, CancellationToken ct)
    {
        if (body.Label is null || body.Label.Length is < 1 or > 300) throw Problems.Invalid("label", "length", "Give a name of 1 to 300 characters.");
        EntryLogic.Text(body.Kind, "kind", 64);
        EntryLogic.Text(body.Url, "url", 2000);
        EntryLogic.Text(body.ExternalRef, "externalRef", 200);
        EntryLogic.Text(body.ExternalSystem, "externalSystem", 100);
        EntryLogic.Text(body.Reference, "reference", 200);
        if (body.Url is not null && !(Uri.TryCreate(body.Url, UriKind.Absolute, out var uri) && (uri.Scheme == "https" || uri.Scheme == "http") && uri.Host.Length > 0))
            throw Problems.Of("validation_error", "A link must be a web address starting with https:// or http://.");
        var kind = await db.LinkKinds.FirstOrDefaultAsync(k => k.Key == body.Kind && k.Active, ct)
                   ?? throw Problems.Of("unknown_key", "That kind is not on your list of link kinds.");
        var entry = await entries.EnsureEntry(obligationId, ct);
        InternalItem item;
        if (body.InternalItemId is { } itemId)
        {
            if (body.Reference is not null || body.ExternalSystem is not null || body.OwnerId is not null || body.OwnerTeamId is not null
                || body.OrgUnitId is not null || body.LastReviewedOn is not null || body.NextReviewOn is not null)
                throw Problems.Of("validation_error", "Pick an item or describe a new one, not both.");
            item = await db.InternalItems.FirstOrDefaultAsync(i => i.Id == itemId && i.Active, ct) ?? throw Problems.NotFound("That item is not here.");
            if (item.KindId != kind.Id) throw Problems.Of("validation_error", "That item is of another kind.");
            if (await db.InternalLinks.AnyAsync(l => l.TenantObligationId == entry.Id && l.InternalItemId == item.Id && l.RemovedAt == null, ct))
                throw AlreadyLinked();
        }
        else
        {
            item = await CreateItem(kind, body, ct);
        }
        var link = new InternalLink
        {
            Id = Guid.CreateVersion7(), TenantObligationId = entry.Id, InternalItemId = item.Id, Label = body.Label,
            Url = body.Url ?? item.Url, ExternalRef = body.ExternalRef ?? item.ExternalRef, CreatedById = caller.RequireUserId(),
            CreatedAt = clock.GetUtcNow().UtcDateTime,
        };
        db.InternalLinks.Add(link);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw AlreadyLinked();
        }
        await auditor.Record(new AuditEntry(LinkAdded, "internal_link", link.Id, link.Label, "Internal item linked.",
            After: new { obligationId, internalItemId = item.Id, kind = kind.Key }), ct);
        var written = await db.InternalLinks.Include(l => l.InternalItem).Include(l => l.CreatedBy).FirstAsync(l => l.Id == link.Id, ct);
        return Out(written, await reading.Vocab("link_kind", [kind.Id], ct));
    }

    private async Task<InternalItem> CreateItem(LinkKind kind, RegisterInternalLinkBody body, CancellationToken ct)
    {
        if (body.OwnerId is not null && body.OwnerTeamId is not null) throw Problems.Of("validation_error", "An item is owned by a person or a team, not both.");
        if (body.OwnerId is { } owner && !await db.Memberships.AnyAsync(m => m.UserId == owner && m.DeactivatedAt == null, ct))
            throw Problems.Of("validation_error", "The owner is not a member of your bank.");
        if (body.OwnerTeamId is { } team && !await db.Teams.AnyAsync(t => t.Id == team && t.Active, ct))
            throw Problems.Of("validation_error", "That team is not one of your bank's teams.");
        if (body.OrgUnitId is { } unit && !await db.OrgUnits.AnyAsync(u => u.Id == unit, ct))
            throw Problems.Of("validation_error", "That part of the organisation is not here.");
        if (await db.InternalItems.AnyAsync(i => i.KindId == kind.Id && i.Name == body.Label, ct))
            throw Problems.Of("duplicate_key", "An item of that kind and name exists already; pick it instead.");
        var item = new InternalItem
        {
            Id = Guid.CreateVersion7(), KindId = kind.Id, Name = body.Label, Reference = body.Reference ?? "", Url = body.Url ?? "",
            OwnerUserId = body.OwnerId, OwnerTeamId = body.OwnerTeamId, OrgUnitId = body.OrgUnitId, ExternalSystem = body.ExternalSystem ?? "",
            ExternalRef = body.ExternalRef ?? "", LastReviewedOn = body.LastReviewedOn, NextReviewOn = body.NextReviewOn, Active = true,
        };
        db.InternalItems.Add(item);
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(ItemCreated, "internal_item", item.Id, item.Name, "Internal item created.",
            After: new { kind = kind.Key, orgUnitId = body.OrgUnitId, ownerId = body.OwnerId, ownerTeamId = body.OwnerTeamId }), ct);
        return item;
    }

    public async Task Remove(Guid linkId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlAsync($"SELECT 1 FROM internal_link WHERE id = {linkId} FOR UPDATE", ct);
        var link = await db.InternalLinks.AsTracking().FirstOrDefaultAsync(l => l.Id == linkId && l.RemovedAt == null, ct)
                   ?? throw Problems.NotFound("That link is not here.");
        link.RemovedAt = clock.GetUtcNow().UtcDateTime;
        link.RemovedById = caller.RequireUserId();
        await db.SaveChangesAsync(ct);
        await auditor.Record(new AuditEntry(LinkRemoved, "internal_link", link.Id, link.Label, "Internal item unlinked.",
            Before: new { removedAt = (DateTime?)null }, After: new { removedAt = link.RemovedAt, internalItemId = link.InternalItemId }), ct);
    }
}
