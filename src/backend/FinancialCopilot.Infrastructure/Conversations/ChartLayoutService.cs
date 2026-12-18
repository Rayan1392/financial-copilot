using System.Text;
using System.Text.Json;
using FinancialCopilot.Application.Authentication;
using FinancialCopilot.Billing.Contracts;
using FinancialCopilot.Infrastructure.Conversations.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FinancialCopilot.Infrastructure.Conversations;

public sealed record LayoutResult(int Status, object? Value = null);

public sealed class ChartLayoutService(ConversationDbContext db, IBillableAccountResolver accounts,
    ISubscriptionPlanRepository plans, LayoutAnchors anchors)
{
    public async Task<LayoutResult> ExecuteAsync(CurrentActor actor, LayoutRequest r, CancellationToken ct, bool advanced = false)
    {
        if (actor.UserId is not Guid owner || owner == Guid.Empty || actor.ApiClientId.HasValue) return new(403);
        var tenant = actor.TenantId;
        var scope = $"{tenant:N}/{owner:N}";
        if (r.Action != "list" && r.Owner != scope) return new(403);
        var rows = db.ChartLayouts.Where(x => x.TenantId == tenant && x.OwnerId == owner);
        var active = rows.Where(x => !x.Deleted);
        var named = active.Where(x => x.Kind != "slot");
        var writing = r.Action is not ("list" or "open" or "slot");
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        if (writing)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({scope}, 215))", ct);
        var account = await accounts.ResolveAsync(new BillableActorContext(actor.ActorId, tenant, owner, null, null), ct);
        var plan = await plans.FindForCustomerAsync(account.Id, ct);
        int limit = ChartDocument.Limit(plan?.Code);
        if (limit == 0) return new(403);
        var paid = limit > 1;
        if (r.Action == "list")
        {
            if (r.Offset < 0 || !ChartDocument.ValidContext(r.Context)) return new(400);
            var prefix = r.Context!.Split('/')[0] + "/";
            var last = paid ? await active.Where(x => x.Slot != null && x.Slot.StartsWith(prefix))
                .OrderByDescending(x => x.Updated).Select(x => x.Slot).FirstOrDefaultAsync(ct) : null;
            var items = await named.OrderByDescending(x => x.Updated).ThenBy(x => x.Id).Skip(r.Offset).Take(50)
                .Select(x => new { x.Id, x.Name, x.Kind, x.Context, x.Revision, x.Updated, x.EditableTemplate }).ToListAsync(ct);
            return new(200, new { owner = scope, limit, paid, last, items, used = await named.CountAsync(ct) });
        }
        var slot = r.Action is "slot" or "autosave";
        if (slot && (!paid || !ChartDocument.ValidContext(r.Context))) return new(403);
        var row = slot ? await active.SingleOrDefaultAsync(x => x.Slot == r.Context, ct)
            : await rows.SingleOrDefaultAsync(x => x.Id == r.Id, ct);
        int storedVersion = 1;
        if (row is { Deleted: false })
        {
            using var existing = JsonDocument.Parse(row.Document);
            if (!existing.RootElement.TryGetProperty("version", out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out storedVersion) ||
                storedVersion is not (1 or 2) || storedVersion > r.ClientVersion)
                return new(426);
        }
        if (!writing)
        {
            if (row is null && slot) return new(200, new { revision = 0 });
            if (row is null || row.Deleted || row.Kind == "slot" && !paid) return new(404);
            ChartDocument? doc;
            try { doc = JsonSerializer.Deserialize<ChartDocument>(row.Document, ChartDocument.Json); }
            catch (JsonException) { return new(409); }
            if (doc is null || !doc.Valid(row.Kind == "template")) return new(409);
            var loaded = await anchors.ResolveAsync(doc, row.Context, row.Evidence, ct);
            if (loaded.Review) return new(409, new { review = true });
            return new(200, new { row.Id, row.Context, row.Revision, document = doc });
        }
        if (r.Mutation == Guid.Empty || r.Id == Guid.Empty) return new(400);
        if (!paid && row?.Kind == "slot") return new(403);
        if (row?.Mutation == r.Mutation) return new(200, new { row.Id, row.Revision });
        if (row?.Deleted == true || (row?.Revision ?? 0) != r.Revision) return new(409);
        if (row is null)
        {
            if (!slot && r.Action != "create") return new(404);
            if (!slot && r.Kind is not ("template" or "chart")) return new(400);
            if (!paid && r.Kind != "template") return new(403);
            if (!slot && await named.CountAsync(x => paid || x.Kind == "template", ct) >= limit) return new(409);
            if (slot && await rows.AnyAsync(x => x.Id == r.Id, ct)) return new(409);
            row = new ChartLayoutRow { Id = r.Id, OwnerId = owner, TenantId = tenant, Kind = slot ? "slot" : r.Kind!,
                Context = r.Kind == "template" && !slot ? null : r.Context, Slot = slot ? r.Context : null,
                EditableTemplate = !paid };
            db.ChartLayouts.Add(row);
        }
        else if (r.Action == "create" || !slot && row.Kind == "slot") return new(409);
        if (!paid && r.Action != "delete" && (row.Kind != "template" || !row.EditableTemplate && r.Action != "choose"))
            return new(403);
        switch (r.Action)
        {
            case "choose" when row.Kind == "template" && !paid:
                await active.Where(x => x.EditableTemplate).ExecuteUpdateAsync(s => s.SetProperty(x => x.EditableTemplate, false), ct);
                row.EditableTemplate = true;
                db.Entry(row).Property(x => x.EditableTemplate).IsModified = true;
                break;
            case "delete":
                row.Deleted = true;
                row.Name = "";
                row.Context = null;
                row.Document = row.Evidence = "{}";
                break;
            case "rename":
            case "create":
            case "replace":
            case "autosave":
                if (!slot && r.Action != "replace")
                {
                    if (string.IsNullOrWhiteSpace(r.Name) || r.Name.Length > 80 || r.Name.Any(char.IsControl)) return new(400);
                    row.Name = r.Name.Trim();
                }
                if (r.Action == "rename") break;
                if (r.Action == "replace" && r.Kind != row.Kind) return new(400);
                if (row.Kind != "template" && (!ChartDocument.ValidContext(row.Context) || row.Context != r.Context)) return new(400);
                if (r.Document is not JsonElement payload) return new(400);
                if (Encoding.UTF8.GetByteCount(payload.GetRawText()) > 65536) return new(413);
                ChartDocument? document;
                try { document = payload.Deserialize<ChartDocument>(ChartDocument.Json); }
                catch (JsonException) { return new(400); }
                if (document is null || !document.Valid(row.Kind == "template")) return new(400);
                if (storedVersion == 2 && document.Version == 1)
                    document = document with { Version = 2 };
                if (document.Version == 2 && (!advanced || r.ClientVersion < 2)) return new(426);
                var result = await anchors.ResolveAsync(document, row.Context, null, ct);
                if (result.Review) return new(409, new { review = true });
                row.Document = JsonSerializer.Serialize(document, ChartDocument.Json);
                if (Encoding.UTF8.GetByteCount(row.Document) > 65536) return new(413);
                row.Evidence = result.Evidence;
                break;
            default: return new(400);
        }
        row.Revision++;
        row.Mutation = r.Mutation;
        row.Updated = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new(200, new { row.Id, row.Revision });
    }
}
