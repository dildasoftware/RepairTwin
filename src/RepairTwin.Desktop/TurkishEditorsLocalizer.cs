using DevExpress.XtraEditors.Controls;

namespace RepairTwin.Desktop;

/// <summary>Onay kutularındaki düğmeleri Türkçe gösterir; diğer metinler DevExpress varsayılanında kalır.</summary>
internal sealed class TurkishEditorsLocalizer : Localizer
{
    public override string GetLocalizedString(StringId id) => id switch
    {
        StringId.XtraMessageBoxYesButtonText => "Evet",
        StringId.XtraMessageBoxNoButtonText => "Hayır",
        StringId.XtraMessageBoxOkButtonText => "Tamam",
        StringId.XtraMessageBoxCancelButtonText => "Vazgeç",
        _ => base.GetLocalizedString(id)
    };
}
