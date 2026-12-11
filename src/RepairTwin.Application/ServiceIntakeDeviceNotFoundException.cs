namespace RepairTwin.Application;

public sealed class ServiceIntakeDeviceNotFoundException()
    : InvalidOperationException("Seçilen cihaz kaydı bulunamadı.");
