using System.Net.Http.Headers;
using RepairTwin.Application;

namespace RepairTwin.ApiClient;

public sealed record CentralWorkOrderView(CentralWorkOrder? Order, EntityTagHeaderValue? VersionTag);
