namespace RepairTwin.ApiClient;

/// <summary>Müşteriye verilecek takip bağlantısı. Adres yalnız açıldığı anda bilinir; sunucu yalnız özetini saklar.</summary>
public sealed record CentralTrackingLink(Uri Address, DateTimeOffset ExpiresAt);
