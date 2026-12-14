using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;
using ReptileMarket.Frontend.Services;

namespace ReptileMarket.Frontend
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebAssemblyHostBuilder.CreateDefault(args);
            builder.RootComponents.Add<App>("#app");
            builder.RootComponents.Add<HeadOutlet>("head::after");

            var apiBaseAddress = builder.Configuration["BackendApiBaseUrl"] ?? "http://localhost:8000/";
            builder.Services.AddScoped(_ => new HttpClient { BaseAddress = new Uri(apiBaseAddress) });
            builder.Services.AddScoped<AuthSession>();
            builder.Services.AddScoped<MarketplaceApi>();
            builder.Services.AddScoped<AccountState>();
            builder.Services.AddScoped<ProductStore>();
            builder.Services.AddScoped<ChatStore>();

            await builder.Build().RunAsync();
        }
    }
}
