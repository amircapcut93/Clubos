using ClubOS.Core.Enums;
using ClubOS.Core.Interfaces;
using ClubOS.Hardware.Drivers;
using ClubOS.Hardware.Options;
using ClubOS.Hardware.Protocols;
using ClubOS.Hardware.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ClubOS.Tests;

// Helper to calculate checksum matching EnrollmentCommands private method
file static class TestChecksum
{
    public static byte Calculate(byte[] data)
    {
        byte sum = 0;
        foreach (var b in data) sum += b;
        return (byte)(~sum + 1); // Two's complement
    }
}

public sealed class FingerprintEnrollmentCoordinatorTests
{
    private readonly Mock<ILogger<FingerprintEnrollmentCoordinator>> _loggerMock;
    private readonly HardwareRuntimeOptions _isolatedOptions;

    public FingerprintEnrollmentCoordinatorTests()
    {
        _loggerMock = new Mock<ILogger<FingerprintEnrollmentCoordinator>>();

        _isolatedOptions = new HardwareRuntimeOptions
        {
            AllowNonLoopbackTargets = false,
            AccessTerminal101Port = 43101,
            ConnectTimeoutMs = 1500,
            ReceiveTimeoutMs = 1500
        };
    }

    private ResilientAccessTerminalListener CreateListener(HardwareRuntimeOptions options)
    {
        return new ResilientAccessTerminalListener(options);
    }

    private FingerprintEnrollmentCoordinator CreateCoordinator(HardwareRuntimeOptions options)
    {
        var listener = CreateListener(options);
        return new FingerprintEnrollmentCoordinator(
            listener,
            _loggerMock.Object,
            Options.Create(options));
    }

    private static AccessScanEvent CreateScan(uint terminalUserId) => 
        new("Terminal .101", 43101, null, (int?)terminalUserId, DateTime.UtcNow);

    [Fact]
    public async Task StartEnrollmentAsync_InIsolatedMode_CompletesWithThreeScans()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var enrollmentTask = coordinator.StartEnrollmentAsync(
            memberId: 123,
            terminalUserId: 5001,
            fingerIndex: 1,
            timeoutSeconds: 30);

        // Process 3 scans to complete enrollment
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));

        var result = await enrollmentTask;

        Assert.True(result.Success);
        Assert.Equal(EnrollmentStep.Completed, result.FinalStep);
        Assert.NotNull(result.FinalTemplate);
        Assert.Equal(498, result.FinalTemplate!.Length);
        Assert.Equal(123, result.MemberId);
        Assert.Equal(5001u, result.TerminalUserId);
        Assert.Equal((byte)1, result.FingerIndex);
    }

    [Fact]
    public async Task StartEnrollmentAsync_InIsolatedMode_GeneratesValid498ByteTemplate()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 1001, 2, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(1001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(1001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(1001));
        var result = await enrollmentTask;

        Assert.True(result.Success);
        Assert.Equal(498, result.FinalTemplate!.Length);
        Assert.Contains(result.FinalTemplate, b => b != 0);
        Assert.Contains(result.FinalTemplate, b => b != 0xFF);
    }

    [Fact]
    public async Task StartEnrollmentAsync_RejectsConcurrentEnrollment()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var task1 = coordinator.StartEnrollmentAsync(1, 1001, 1, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(1001)); // Advance step 1
        
        var result2 = await coordinator.StartEnrollmentAsync(2, 1002, 1, 30);

        Assert.False(result2.Success);
        Assert.Equal(EnrollmentStep.Cancelled, result2.FinalStep);
        Assert.Contains("ثبت‌نام دیگری در حال انجام است", result2.Message);

        // Complete first enrollment
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(1001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(1001));
        await task1;
    }

    [Fact]
    public async Task StartEnrollmentAsync_CompletesWithinTimeout()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 2001, 3, 10);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(2001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(2001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(2001));
        var result = await enrollmentTask;

        Assert.True(result.Success);
        Assert.Equal(EnrollmentStep.Completed, result.FinalStep);
    }

    [Fact]
    public async Task ProcessEnrollmentScanAsync_ReturnsNullWhenNoEnrollmentInProgress()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var result = await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));

        Assert.Null(result);
    }

    [Fact]
    public async Task ProcessEnrollmentScanAsync_AdvancesThroughSteps()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 3001, 1, 30);

        var result1 = await coordinator.ProcessEnrollmentScanAsync(CreateScan(3001));
        Assert.NotNull(result1);
        Assert.Equal(EnrollmentStep.Step2_SecondScan, result1!.Step);
        Assert.True(result1.Success);
        Assert.Equal(166, result1.PartialTemplate!.Length);

        var result2 = await coordinator.ProcessEnrollmentScanAsync(CreateScan(3001));
        Assert.NotNull(result2);
        Assert.Equal(EnrollmentStep.Step3_FinalScan, result2!.Step);
        Assert.True(result2.Success);
        Assert.Equal(166, result2.PartialTemplate!.Length);

        var result3 = await coordinator.ProcessEnrollmentScanAsync(CreateScan(3001));
        Assert.NotNull(result3);
        Assert.Equal(EnrollmentStep.Completed, result3!.Step);
        Assert.True(result3.Success);
        Assert.Equal(498, result3.PartialTemplate!.Length);

        var finalResult = await enrollmentTask;
        Assert.True(finalResult.Success);
        Assert.Equal(EnrollmentStep.Completed, finalResult.FinalStep);
        Assert.Equal(498, finalResult.FinalTemplate!.Length);
    }

    [Fact]
    public async Task CancelEnrollmentAsync_ReturnsCancelledResultWhenNoActiveEnrollment()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var result = await coordinator.CancelEnrollmentAsync("Test cancellation");

        Assert.False(result.Success);
        Assert.Equal(EnrollmentStep.Cancelled, result.FinalStep);
        Assert.Equal("هیچ ثبت نام فعالی وجود ندارد", result.Message);
    }

    [Fact]
    public async Task CancelEnrollmentAsync_CancelsActiveEnrollment()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 4001, 1, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(4001)); // Start enrollment
        
        var cancelResult = await coordinator.CancelEnrollmentAsync("User cancelled");
        
        Assert.False(cancelResult.Success);
        Assert.Equal(EnrollmentStep.Cancelled, cancelResult.FinalStep);
        Assert.Contains("User cancelled", cancelResult.Message);

        var finalResult = await enrollmentTask;
        Assert.False(finalResult.Success);
        Assert.Equal(EnrollmentStep.Cancelled, finalResult.FinalStep);
    }

    [Fact]
    public async Task IsEnrollmentInProgress_ReturnsTrueDuringEnrollment()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        Assert.False(coordinator.IsEnrollmentInProgress);

        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 5001, 1, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));
        
        Assert.True(coordinator.IsEnrollmentInProgress);

        await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(5001));
        await enrollmentTask;
        
        Assert.False(coordinator.IsEnrollmentInProgress);
    }

    [Fact]
    public async Task StartEnrollmentAsync_WithDifferentFingerIndices_ProducesDifferentTemplates()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var task1 = coordinator.StartEnrollmentAsync(1, 6001, 1, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6001));
        var result1 = await task1;

        var task2 = coordinator.StartEnrollmentAsync(2, 6002, 2, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6002));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6002));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6002));
        var result2 = await task2;

        var task3 = coordinator.StartEnrollmentAsync(3, 6003, 3, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6003));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6003));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(6003));
        var result3 = await task3;

        Assert.True(result1.Success);
        Assert.True(result2.Success);
        Assert.True(result3.Success);

        Assert.NotEqual(result1.FinalTemplate, result2.FinalTemplate);
        Assert.NotEqual(result2.FinalTemplate, result3.FinalTemplate);
        Assert.NotEqual(result1.FinalTemplate, result3.FinalTemplate);
    }

    [Fact]
    public async Task StartEnrollmentAsync_MultipleEnrollmentsSequentially_AllSucceed()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        for (int i = 1; i <= 5; i++)
        {
            var task = coordinator.StartEnrollmentAsync(i, (uint)(7000 + i), (byte)(i % 3 + 1), 30);
            await coordinator.ProcessEnrollmentScanAsync(CreateScan(7000 + (uint)i));
            await coordinator.ProcessEnrollmentScanAsync(CreateScan(7000 + (uint)i));
            await coordinator.ProcessEnrollmentScanAsync(CreateScan(7000 + (uint)i));
            var result = await task;
            
            Assert.True(result.Success, $"Enrollment {i} failed: {result.Message}");
            Assert.Equal(EnrollmentStep.Completed, result.FinalStep);
            Assert.Equal(498, result.FinalTemplate!.Length);
        }
    }

    [Fact]
    public async Task ProcessEnrollmentScanAsync_AfterCompletion_ReturnsNull()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var task = coordinator.StartEnrollmentAsync(1, 8001, 1, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(8001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(8001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(8001));
        await task;
        
        var result = await coordinator.ProcessEnrollmentScanAsync(CreateScan(8001));

        Assert.Null(result);
    }

    [Fact]
    public async Task EnrollmentStepResult_ContainsValidPartialTemplates()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 9001, 1, 30);

        var r1 = await coordinator.ProcessEnrollmentScanAsync(CreateScan(9001));
        Assert.NotNull(r1);
        Assert.Equal(166, r1!.PartialTemplate!.Length);
        
        var r2 = await coordinator.ProcessEnrollmentScanAsync(CreateScan(9001));
        Assert.NotNull(r2);
        Assert.Equal(166, r2!.PartialTemplate!.Length);
        
        var r3 = await coordinator.ProcessEnrollmentScanAsync(CreateScan(9001));
        Assert.NotNull(r3);
        Assert.Equal(498, r3!.PartialTemplate!.Length);

        await enrollmentTask;
    }

    [Fact]
    public void EnrollmentCommands_BuildStartEnrollFrame_ProducesValidFrame()
    {
        var frame = EnrollmentCommands.BuildStartEnrollFrame(5001, 1);
        
        Assert.NotNull(frame);
        Assert.True(frame.Length >= 7);
        Assert.Equal(0x55, frame[0]);
        Assert.Equal(0xAA, frame[1]);
        Assert.Equal(EnrollmentCommands.CMD_START_ENROLL, frame[2]);
    }

    [Fact]
    public void EnrollmentCommands_BuildContinueEnrollFrame_ProducesValidFrame()
    {
        var frame = EnrollmentCommands.BuildContinueEnrollFrame(5001, 1, 2);
        
        Assert.NotNull(frame);
        Assert.Equal(0x55, frame[0]);
        Assert.Equal(0xAA, frame[1]);
        Assert.Equal(EnrollmentCommands.CMD_CONTINUE_ENROLL, frame[2]);
        Assert.Equal(2, frame[frame.Length - 2]);
    }

    [Fact]
    public void EnrollmentCommands_BuildCancelEnrollFrame_ProducesValidFrame()
    {
        var frame = EnrollmentCommands.BuildCancelEnrollFrame(5001);
        
        Assert.NotNull(frame);
        Assert.Equal(0x55, frame[0]);
        Assert.Equal(0xAA, frame[1]);
        Assert.Equal(EnrollmentCommands.CMD_CANCEL_ENROLL, frame[2]);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesOkResponse()
    {
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_START_ENROLL, EnrollmentCommands.RESP_OK, 1 };
        frame.Add(TestChecksum.Calculate(frame.ToArray()));
        var response = frame.ToArray();

        var result = EnrollmentCommands.ParseEnrollmentResponse(response);
        
        Assert.True(result.Success);
        Assert.Equal(EnrollmentStep.Step2_SecondScan, result.Step);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesDuplicateResponse()
    {
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_START_ENROLL, EnrollmentCommands.RESP_DUPLICATE, 0 };
        frame.Add(TestChecksum.Calculate(frame.ToArray()));
        var response = frame.ToArray();

        var result = EnrollmentCommands.ParseEnrollmentResponse(response);
        
        Assert.False(result.Success);
        Assert.Equal(EnrollmentStep.DuplicateOrRejected, result.Step);
        Assert.Contains("تکراری", result.Message);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesCompleteResponse()
    {
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_GET_ENROLL_RESULT, EnrollmentCommands.RESP_COMPLETE, 3 };
        frame.AddRange(new byte[498]);
        frame.Add(TestChecksum.Calculate(frame.ToArray()));
        var response = frame.ToArray();

        var result = EnrollmentCommands.ParseEnrollmentResponse(response);
        
        Assert.True(result.Success);
        Assert.Equal(EnrollmentStep.Completed, result.Step);
        Assert.NotNull(result.PartialTemplate);
        Assert.Equal(498, result.PartialTemplate!.Length);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesInvalidResponse()
    {
        var response = new byte[] { 0x00, 0x01 };
        
        var result = EnrollmentCommands.ParseEnrollmentResponse(response);
        
        Assert.False(result.Success);
        Assert.Equal(EnrollmentStep.Cancelled, result.Step);
        Assert.Contains("نامعتبر", result.Message);
    }



    [Fact]
    public async Task ProcessEnrollmentScanAsync_LogsScanCount()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);
        
        var enrollmentTask = coordinator.StartEnrollmentAsync(1, 12001, 1, 30);
        
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(12001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(12001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(12001));
        
        await enrollmentTask;
        
        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Information,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("اسکن ثبت‌نام دریافت شد")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.AtLeast(3));
    }

    [Fact]
    public void EnrollmentStep_Enum_HasExpectedValues()
    {
        Assert.Equal(1, (int)EnrollmentStep.Step1_FirstScan);
        Assert.Equal(2, (int)EnrollmentStep.Step2_SecondScan);
        Assert.Equal(3, (int)EnrollmentStep.Step3_FinalScan);
        Assert.Equal(4, (int)EnrollmentStep.Completed);
        Assert.Equal(5, (int)EnrollmentStep.Cancelled);
        Assert.Equal(6, (int)EnrollmentStep.DuplicateOrRejected);
    }

    [Fact]
    public void EnrollmentCommands_CommandCodes_AreDistinct()
    {
        var codes = new[]
        {
            EnrollmentCommands.CMD_START_ENROLL,
            EnrollmentCommands.CMD_CONTINUE_ENROLL,
            EnrollmentCommands.CMD_CANCEL_ENROLL,
            EnrollmentCommands.CMD_GET_ENROLL_RESULT
        };
        
        Assert.Equal(4, codes.Distinct().Count());
    }

    [Fact]
    public void EnrollmentCommands_ResponseCodes_AreDistinct()
    {
        var codes = new[]
        {
            EnrollmentCommands.RESP_OK,
            EnrollmentCommands.RESP_NEED_MORE,
            EnrollmentCommands.RESP_DUPLICATE,
            EnrollmentCommands.RESP_FAILED,
            EnrollmentCommands.RESP_COMPLETE
        };
        
        Assert.Equal(5, codes.Distinct().Count());
    }

    [Fact]
    public async Task StartEnrollmentAsync_InIsolatedMode_LogsIsolatedWarning()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var task = coordinator.StartEnrollmentAsync(42, 13001, 1, 30);
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(13001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(13001));
        await coordinator.ProcessEnrollmentScanAsync(CreateScan(13001));
        await task;

        _loggerMock.Verify(
            x => x.Log(
                LogLevel.Warning,
                It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((v, t) => v.ToString()!.Contains("حالت ایزوله فعال است")),
                It.IsAny<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()),
            Times.Once);
    }

    [Fact]
    public async Task CancelEnrollmentAsync_CalledTwice_ReturnsNoActiveOnSecondCall()
    {
        using var coordinator = CreateCoordinator(_isolatedOptions);

        var task = coordinator.StartEnrollmentAsync(1, 14001, 1, 30);
        var first = await coordinator.CancelEnrollmentAsync("First cancel");
        var second = await coordinator.CancelEnrollmentAsync("Second cancel");
        var final = await task;

        Assert.False(first.Success);
        Assert.Equal("First cancel", first.Message);
        Assert.False(final.Success);
        Assert.Equal("First cancel", final.Message);
        Assert.False(second.Success);
        Assert.Equal("هیچ ثبت نام فعالی وجود ندارد", second.Message);
    }

    [Fact]
    public void EnrollmentCommands_BuildStartEnrollFrame_EncodesLittleEndianUserIdAndChecksum()
    {
        const uint userId = 0x01020304;
        const byte fingerIndex = 2;

        var frame = EnrollmentCommands.BuildStartEnrollFrame(userId, fingerIndex);

        Assert.Equal(10, frame.Length);
        Assert.Equal(0x55, frame[0]);
        Assert.Equal(0xAA, frame[1]);
        Assert.Equal(EnrollmentCommands.CMD_START_ENROLL, frame[2]);
        Assert.Equal(0x00, frame[3]);
        Assert.Equal(BitConverter.GetBytes(userId), frame[4..8]);
        Assert.Equal(fingerIndex, frame[8]);
        Assert.Equal(TestChecksum.Calculate(frame[..^1]), frame[^1]);
    }

    [Fact]
    public void EnrollmentCommands_BuildGetEnrollResultFrame_ProducesValidFrame()
    {
        const uint userId = 5001;
        const byte fingerIndex = 3;

        var frame = EnrollmentCommands.BuildGetEnrollResultFrame(userId, fingerIndex);

        Assert.Equal(10, frame.Length);
        Assert.Equal(0x55, frame[0]);
        Assert.Equal(0xAA, frame[1]);
        Assert.Equal(EnrollmentCommands.CMD_GET_ENROLL_RESULT, frame[2]);
        Assert.Equal(BitConverter.GetBytes(userId), frame[4..8]);
        Assert.Equal(fingerIndex, frame[8]);
        Assert.Equal(TestChecksum.Calculate(frame[..^1]), frame[^1]);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesNeedMoreWithPartialTemplate()
    {
        var partial = new byte[] { 0x11, 0x22, 0x33, 0x44 };
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_CONTINUE_ENROLL, EnrollmentCommands.RESP_NEED_MORE, 2 };
        frame.AddRange(partial);
        frame.Add(TestChecksum.Calculate(frame.ToArray()));

        var result = EnrollmentCommands.ParseEnrollmentResponse(frame.ToArray());

        Assert.True(result.Success);
        Assert.Equal(EnrollmentStep.Step3_FinalScan, result.Step);
        Assert.Equal(partial, result.PartialTemplate);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesFailedResponse()
    {
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_START_ENROLL, EnrollmentCommands.RESP_FAILED, 1 };
        frame.Add(TestChecksum.Calculate(frame.ToArray()));

        var result = EnrollmentCommands.ParseEnrollmentResponse(frame.ToArray());

        Assert.False(result.Success);
        Assert.Equal(EnrollmentStep.Cancelled, result.Step);
        Assert.Contains("ناموفق", result.Message);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesUnknownResponseCode()
    {
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_START_ENROLL, 0xFE, 0 };
        frame.Add(TestChecksum.Calculate(frame.ToArray()));

        var result = EnrollmentCommands.ParseEnrollmentResponse(frame.ToArray());

        Assert.False(result.Success);
        Assert.Equal(EnrollmentStep.Cancelled, result.Step);
        Assert.Contains("0xFE", result.Message);
    }

    [Fact]
    public void EnrollmentCommands_ParseEnrollmentResponse_HandlesCompleteResponseTooShort()
    {
        var frame = new List<byte> { 0x55, 0xAA, EnrollmentCommands.CMD_GET_ENROLL_RESULT, EnrollmentCommands.RESP_COMPLETE, 3 };
        frame.AddRange(new byte[10]);
        frame.Add(TestChecksum.Calculate(frame.ToArray()));

        var result = EnrollmentCommands.ParseEnrollmentResponse(frame.ToArray());

        Assert.True(result.Success);
        Assert.Equal(EnrollmentStep.Completed, result.Step);
        Assert.Null(result.PartialTemplate);
    }
}
