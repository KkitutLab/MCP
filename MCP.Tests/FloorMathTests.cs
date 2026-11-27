using Xunit;

namespace MCP.Tests;

public class FloorMathTests {
    [Theory]
    [InlineData(-1, 5, 2, -1)]
    [InlineData(0, 5, 2, 0)]
    [InlineData(5, 5, 2, 5)]
    [InlineData(6, 5, 2, 8)]
    [InlineData(10, 5, 2, 12)]
    [InlineData(6, 5, 1, 7)]
    [InlineData(6, 5, 3, 9)]
    public void ShiftFloorOnInsert_MovesOnlyLaterFloors(int floor, int after, int count, int expected) {
        Assert.Equal(expected, FloorMath.ShiftFloorOnInsert(floor, after, count));
    }

    [Theory]
    [InlineData(-1, 5, -1)]
    [InlineData(0, 5, 0)]
    [InlineData(4, 5, 4)]
    [InlineData(5, 5, 5)]
    [InlineData(6, 5, 5)]
    [InlineData(10, 5, 9)]
    public void ShiftFloorOnRemove_MovesOnlyLaterFloors(int floor, int index, int expected) {
        Assert.Equal(expected, FloorMath.ShiftFloorOnRemove(floor, index));
    }

    [Theory]
    [InlineData(5, 5, 1, 5)]
    [InlineData(6, 5, 1, 7)]
    [InlineData(7, 5, 3, 10)]
    [InlineData(4, 5, 1, 4)]
    public void ShiftStartRef_OnlyShiftsValuesAfterTheInsertPoint(int value, int at, int delta, int expected) {
        Assert.Equal(expected, FloorMath.ShiftStartRef(value, at, delta));
    }

    [Theory]
    [InlineData(5, 5, 1, 4)]
    [InlineData(4, 5, 1, 3)]
    [InlineData(6, 5, 1, 6)]
    [InlineData(5, 5, 2, 3)]
    [InlineData(0, 5, 1, -1)]
    public void ShiftEndRef_OnlyShiftsValuesBeforeOrAtTheInsertPoint(int value, int at, int delta, int expected) {
        Assert.Equal(expected, FloorMath.ShiftEndRef(value, at, delta));
    }

    [Fact]
    public void InsertAndRemoveAreInverseForLaterFloors() {
        for(int floor = 0; floor < 20; floor++) {
            for(int at = 0; at < 10; at++) {
                var current = FloorMath.ShiftFloorOnInsert(floor, at, 3);
                for(int i = 0; i < 3; i++) {
                    current = FloorMath.ShiftFloorOnRemove(current, at);
                }

                Assert.Equal(floor, current);
            }
        }
    }
}
