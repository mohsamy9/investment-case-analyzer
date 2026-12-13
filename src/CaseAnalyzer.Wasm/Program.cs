using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

// No Blazor components: the page is plain HTML and JavaScript, and calls AnalysisInterop.
await WebAssemblyHostBuilder.CreateDefault(args).Build().RunAsync();
