using RepairTwin.Core;

namespace RepairTwin.Application;

/// <summary>Yerel iş listesinin üst sayaçları. Teslim edilen sayısına iptal ve onarılamayan kayıtlar girmez.</summary>
public sealed record IntakeDashboardCounts(int Open, int Delivered)
{
    public static IntakeDashboardCounts From(IEnumerable<ServiceStatus> statuses)
    {
        var open = 0;
        var delivered = 0;
        foreach (var status in statuses)
        {
            if (!ServiceRequest.IsTerminal(status))
            {
                open++;
            }
            else if (status == ServiceStatus.Delivered)
            {
                delivered++;
            }
        }

        return new IntakeDashboardCounts(open, delivered);
    }
}
