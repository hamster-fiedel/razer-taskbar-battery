namespace RazerTaskbarBattery.Core.Protocol;

public static class FeatureReportBuilder
{
    /// <summary>
    /// Builds a 91-byte request buffer:
    /// [0]=report ID, [1]=status 0x00, [2]=transaction ID, [3..5]=0, [6]=data size,
    /// [7]=class, [8]=command, [9..88]=arguments (all zero for get-commands), [89]=CRC, [90]=0.
    /// </summary>
    public static byte[] Build(RazerCommand command, byte transactionId)
    {
        var report = new byte[RazerProtocol.ReportLength];
        report[RazerProtocol.IndexReportId] = RazerProtocol.ReportId;
        report[RazerProtocol.IndexStatus] = (byte)RazerStatus.NewCommand;
        report[RazerProtocol.IndexTransactionId] = transactionId;
        report[RazerProtocol.IndexDataSize] = command.DataSize;
        report[RazerProtocol.IndexCommandClass] = command.CommandClass;
        report[RazerProtocol.IndexCommandId] = command.CommandId;
        report[RazerProtocol.IndexCrc] = RazerProtocol.ComputeCrc(report);
        return report;
    }
}
