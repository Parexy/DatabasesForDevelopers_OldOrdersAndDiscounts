using Microsoft.EntityFrameworkCore;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Data;
using DatabasesForDevelopers_OldOrdersAndDiscounts.Services;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddRazorPages();

builder.Services.AddDbContext<ShopDbContext>(options =>
{
    options.UseNpgsql(
        builder.Configuration.GetConnectionString("Postgres")
    );
});

builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    return ConnectionMultiplexer.Connect(
        builder.Configuration.GetConnectionString("Redis")!
    );
});

builder.Services.AddScoped<ShoppingCartService>();
builder.Services.AddScoped<DiscountService>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseHttpsRedirection();
app.UseAuthorization();

app.UseSwagger();
app.UseSwaggerUI();

app.MapControllers();
app.MapRazorPages();

app.Run();