using System.Net.Http.Headers;
using RepairTwin.Application;

namespace RepairTwin.ApiClient;

public sealed record CentralWorkOrderStockView(CentralWorkOrderStockPage Page, EntityTagHeaderValue VersionTag);
