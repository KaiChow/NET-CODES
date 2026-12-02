using Microsoft.EntityFrameworkCore;
using WorkTrackerPractice.Contracts;
using WorkTrackerPractice.Data;
using WorkTrackerPractice.Models;

var builder = WebApplication.CreateBuilder(args);

var connection = builder.Configuration.GetConnectionString("Tracker")
    ?? throw new InvalidOperationException("缺少连接字符串 Tracker");

builder.Services.AddDbContext<TrackerDb>(options =>
    options.UseSqlServer(connection));

var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapGet("/ready", async (TrackerDb db, CancellationToken ct) =>
    await db.Database.CanConnectAsync(ct)
        ? Results.Ok(new { database = "connected" })
        : Results.StatusCode(503));

app.MapGet("/api/work-items", async (TrackerDb db, CancellationToken ct) =>
    await db.WorkItems
        .AsNoTracking()
        .OrderByDescending(item => item.Id)
        .Select(item => new WorkItemResponse(
            item.Id,
            item.Title,
            item.Status))
        .ToListAsync(ct));

app.MapGet("/api/work-items/{id:int}", async (
    int id,
    TrackerDb db,
    CancellationToken ct) =>
{
    var item = await db.WorkItems
        .AsNoTracking()
        .SingleOrDefaultAsync(item => item.Id == id, ct);

    return item is null
        ? Results.NotFound()
        : Results.Ok(new WorkItemResponse(
            item.Id,
            item.Title,
            item.Status));
});

app.MapPost("/api/work-items", async (
    CreateWorkItemRequest input,
    TrackerDb db,
    CancellationToken ct) =>
{
    var title = input.Title?.Trim();
    if (string.IsNullOrEmpty(title) || title.Length > 120)
    {
        return Results.ValidationProblem(
            new Dictionary<string, string[]>
            {
                ["title"] = ["标题需要 1 到 120 个字符"]
            });
    }

    var item = new WorkItemEntity
    {
        Title = title,
        Status = "Open"
    };

    db.WorkItems.Add(item);
    await db.SaveChangesAsync(ct);

    var response = new WorkItemResponse(
        item.Id,
        item.Title,
        item.Status);

    return Results.Created($"/api/work-items/{item.Id}", response);
});

app.Run();
