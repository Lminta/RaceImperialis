using static RaceImperialis.Game.GeneratedHighway;
using static RaceImperialis.Game.HighwayGeometry;
using static RaceImperialis.Game.HighwayObjects;

namespace RaceImperialis.Game;

internal enum HighwayDistrict { Residential, Industrial, Agricultural }

internal static class HighwayDistricts
{
    public static HighwayDistrict At(long section) => section == 0 ? HighwayDistrict.Residential :
        (HighwayDistrict)(((Math.Abs(section) - 1) / SectionsPerGroup) % 3);

    public static bool HasSkyConnector(long section) => section != 0 && At(section) != At(section - Math.Sign(section));

    public static int RoadsideTile(HighwayDistrict district, int row, int distance, bool right) => district switch
    {
        HighwayDistrict.Residential => ResidentialTile(row, distance, right),
        HighwayDistrict.Industrial => IndustrialTile(row, distance, right),
        _ => AgriculturalTile(row, distance, right)
    };

    private static int ResidentialTile(int row, int distance, bool right) => distance switch
    {
        1 when row == 14 => NeighborhoodGate,
        1 when row % 32 < 27 => ResidentialFence,
        1 => StoneWall,
        3 when (right ? row is 9 or 24 or 39 : row is 11 or 23 or 41) => HoodedPedestrian,
        4 when row == (right ? 15 : 35) => RoadsideShrine,
        _ => CourtyardGround
    };

    private static int IndustrialTile(int row, int distance, bool right) => distance switch
    {
        1 when row % 24 is >= 6 and <= 15 => ResidentialFence,
        1 => FoundryPanel,
        4 when row == (right ? 10 : 14) => ParkedTruck,
        3 when row == (right ? 12 : 33) => FoundryWorker,
        12 when row == (right ? 36 : 32) => FoundryChimney,
        _ => FoundryGround
    };

    private static int AgriculturalTile(int row, int distance, bool right) => distance switch
    {
        1 => FieldWall,
        4 or 8 or 12 or 16 when row % 4 == distance / 4 % 4 => Wheat,
        10 when row == (right ? 13 : 39) => WindPump,
        6 when row == (right ? 27 : 17) => FieldWorker,
        _ => FieldGround
    };

    public static CivilianModel TrafficModel(HighwayDistrict district, ulong choice) => district switch
    {
        HighwayDistrict.Residential => choice % 3 == 0 ? CivilianModel.Sedan : CivilianModel.Hatchback,
        HighwayDistrict.Industrial => choice % 3 == 0 ? CivilianModel.Sedan : CivilianModel.Wagon,
        _ => choice % 4 == 0 ? CivilianModel.Hatchback : CivilianModel.Wagon
    };
}
