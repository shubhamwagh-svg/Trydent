namespace CFS.YardOps.Application.Common;

public static class ParkingStackRules
{
    public static bool IsValidPhysical20FtStack(int stackNumber)
        => stackNumber > 0 && stackNumber % 2 == 1;

    public static bool IsValid40FtLogicalStack(int stackNumber)
        => stackNumber > 0 && stackNumber % 2 == 0;

    public static int Get40FtLogicalStack(int physicalStackNumber)
    {
        if (!IsValidPhysical20FtStack(physicalStackNumber))
        {
            throw new BadRequestException("Physical parking stack must be a positive odd number.");
        }

        return physicalStackNumber + 1;
    }

    public static int Get40FtLogicalStack(int firstPhysicalStack, int secondPhysicalStack)
    {
        if (!IsValidPhysical20FtStack(firstPhysicalStack) || !IsValidPhysical20FtStack(secondPhysicalStack))
        {
            throw new BadRequestException("Physical parking stacks must be positive odd numbers.");
        }

        if (Math.Abs(firstPhysicalStack - secondPhysicalStack) != 2)
        {
            throw new BadRequestException("40FT physical stacks must be adjacent odd numbers.");
        }

        return (firstPhysicalStack + secondPhysicalStack) / 2;
    }

    public static (int First, int Second) Get40FtPhysicalStacks(int logicalStackNumber)
    {
        if (!IsValid40FtLogicalStack(logicalStackNumber))
        {
            throw new BadRequestException("40FT logical stack must be a positive even number (2, 4, 6, 8, ...).");
        }

        return (logicalStackNumber - 1, logicalStackNumber + 1);
    }
}
