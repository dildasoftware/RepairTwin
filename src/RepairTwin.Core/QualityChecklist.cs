namespace RepairTwin.Core;

public enum QualityTestKind
{
    ReportedFault = 1,
    PhysicalCondition = 2,
    BasicOperation = 3,
    DisplayStability = 4,
    Charging = 5,
    ConnectionStability = 6,
    MechanicalOperation = 7,
    SoftwareOperation = 8
}

public sealed record QualityTest(QualityTestKind Kind, string Label);

public sealed record QualityTestInput(QualityTestKind Kind, bool Passed);

public static class QualityChecklist
{
    public static IReadOnlyList<QualityTest> For(FaultCategory? category) =>
    [
        new(QualityTestKind.ReportedFault, "Bildirilen arıza tekrar kontrolü"),
        new(QualityTestKind.PhysicalCondition, "Kasa ve dış bağlantı kontrolü"),
        category switch
        {
            FaultCategory.Display => new(QualityTestKind.DisplayStability, "Görüntü kararlılığı"),
            FaultCategory.Power => new(QualityTestKind.Charging, "Güç ve şarj çalışması"),
            FaultCategory.Connectivity => new(QualityTestKind.ConnectionStability, "Bağlantı kararlılığı"),
            FaultCategory.Mechanical => new(QualityTestKind.MechanicalOperation, "Mekanik işlev"),
            FaultCategory.Software => new(QualityTestKind.SoftwareOperation, "Yazılım işlevi"),
            _ => new(QualityTestKind.BasicOperation, "Temel çalışma kontrolü")
        }
    ];
}

public sealed class QualityCheckItem
{
    internal QualityCheckItem(QualityTestKind kind, string label, bool passed)
    {
        Kind = kind;
        Label = label;
        Passed = passed;
    }

    public int QualityCheckId { get; private set; }
    public QualityTestKind Kind { get; private set; }
    public string Label { get; private set; }
    public bool Passed { get; private set; }
}
