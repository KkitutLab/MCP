namespace MCP;

internal static class FloorMath {
    public static int ShiftFloorOnInsert(int floor, int after, int count) {
        return floor > after ? floor + count : floor;
    }

    public static int ShiftFloorOnRemove(int floor, int index) {
        return floor > index ? floor - 1 : floor;
    }

    public static int ShiftStartRef(int value, int at, int delta) {
        return value > at ? value + delta : value;
    }

    public static int ShiftEndRef(int value, int at, int delta) {
        return value <= at ? value - delta : value;
    }
}
