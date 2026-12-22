namespace RazerTaskbarBattery.Core.Protocol;

public enum ResponseKind
{
    /// <summary>Status 0x02, matching TID/class/command/size, CRC OK.</summary>
    Valid,
    /// <summary>Buffer is not 91 bytes.</summary>
    WrongLength,
    /// <summary>TID, class or command differ: a reply to someone else's command (e.g. Synapse). Retry.</summary>
    Unrelated,
    /// <summary>Status 0x00: our request is still in the buffer; the device has not answered yet. Retry.</summary>
    Pending,
    /// <summary>Status 0x01. Retry.</summary>
    Busy,
    /// <summary>Status 0x03.</summary>
    Failure,
    /// <summary>Status 0x04: the device (or the receiver talking to a sleeping mouse) timed out. NOT a value.</summary>
    Timeout,
    /// <summary>Status 0x05. NOT a value.</summary>
    NotSupported,
    UnknownStatus,
    WrongDataSize,
    BadCrc,
}

public readonly record struct ValidationResult(ResponseKind Kind, byte Value, string Detail)
{
    public bool IsValid => Kind == ResponseKind.Valid;

    /// <summary>Retrying the same command may succeed.</summary>
    public bool IsRetryable => Kind is ResponseKind.Unrelated or ResponseKind.Pending or ResponseKind.Busy
        or ResponseKind.Timeout or ResponseKind.BadCrc or ResponseKind.WrongDataSize
        or ResponseKind.UnknownStatus or ResponseKind.WrongLength;
}

public static class ResponseValidator
{
    public static ValidationResult Validate(
        ReadOnlySpan<byte> response,
        RazerCommand command,
        byte transactionId,
        bool validateCrc = true)
    {
        if (response.Length != RazerProtocol.ReportLength)
            return new(ResponseKind.WrongLength, 0, $"length {response.Length}, expected {RazerProtocol.ReportLength}");

        byte status = response[RazerProtocol.IndexStatus];
        byte tid = response[RazerProtocol.IndexTransactionId];
        byte cls = response[RazerProtocol.IndexCommandClass];
        byte cmd = response[RazerProtocol.IndexCommandId];

        // Check identity first: an unrelated reply must never be interpreted, whatever its status.
        if (tid != transactionId || cls != command.CommandClass || cmd != command.CommandId)
            return new(ResponseKind.Unrelated, 0,
                $"unrelated response (tid 0x{tid:X2}, class 0x{cls:X2}, cmd 0x{cmd:X2}; expected 0x{transactionId:X2}/0x{command.CommandClass:X2}/0x{command.CommandId:X2})");

        switch ((RazerStatus)status)
        {
            case RazerStatus.Success: break;
            case RazerStatus.NewCommand: return new(ResponseKind.Pending, 0, "status 0x00 (no answer yet)");
            case RazerStatus.Busy: return new(ResponseKind.Busy, 0, "status 0x01 busy");
            case RazerStatus.Failure: return new(ResponseKind.Failure, 0, "status 0x03 failure");
            case RazerStatus.Timeout: return new(ResponseKind.Timeout, 0, "status 0x04 timeout");
            case RazerStatus.NotSupported: return new(ResponseKind.NotSupported, 0, "status 0x05 not supported");
            default: return new(ResponseKind.UnknownStatus, 0, $"unknown status 0x{status:X2}");
        }

        byte size = response[RazerProtocol.IndexDataSize];
        if (size != command.DataSize)
            return new(ResponseKind.WrongDataSize, 0, $"data size 0x{size:X2}, expected 0x{command.DataSize:X2}");

        if (validateCrc)
        {
            byte expected = RazerProtocol.ComputeCrc(response);
            byte actual = response[RazerProtocol.IndexCrc];
            if (expected != actual)
                return new(ResponseKind.BadCrc, 0, $"CRC 0x{actual:X2}, computed 0x{expected:X2}");
        }

        return new(ResponseKind.Valid, response[RazerProtocol.IndexArg1], "ok");
    }
}
