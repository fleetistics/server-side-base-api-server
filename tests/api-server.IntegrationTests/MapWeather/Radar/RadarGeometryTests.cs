using api_server.MapWeather;

namespace api_server.IntegrationTests.MapWeather
{
    public class RadarGeometryTests
    {
        [Theory]
        [InlineData(0, 0)]
        [InlineData(3, 0)]
        [InlineData(4, 1)]
        [InlineData(6, 1)]
        [InlineData(7, 2)]
        [InlineData(12, 2)]
        public void TheLevelFollowsTheZoom(int zoom, int level)
        {
            Assert.Equal(level, RadarGeometry.LevelForZoom(zoom));
        }

        [Fact]
        public void TheLevelsHaveOneFourAndSixteenPicturesAlongASideAndNativeZoomsThreeFiveSeven()
        {
            Assert.Equal(new[] { 1, 4, 16 }, new[] { 0, 1, 2 }.Select(RadarGeometry.Grid));
            Assert.Equal(new[] { 3, 5, 7 }, new[] { 0, 1, 2 }.Select(RadarGeometry.NativeZoom));
            // the native zoom is where 256 * 2^zoom pixels span the world picture of grid * 2048 pixels
            foreach (var level in new[] { 0, 1, 2 })
                Assert.Equal(RadarGeometry.Grid(level) * RadarPicture.Side, 256 << RadarGeometry.NativeZoom(level));
        }

        /// <summary>The tile of a place at a zoom and the radar picture of a level that holds it, from the Web Mercator formulas.</summary>
        private static (int TileX, int TileY, int Col, int Row) place(double latitude, double longitude, int zoom, int grid)
        {
            var u = (longitude + 180) / 360;
            var latitudeRadians = latitude * Math.PI / 180;
            var v = (1 - Math.Log(Math.Tan(latitudeRadians) + 1 / Math.Cos(latitudeRadians)) / Math.PI) / 2;
            return ((int)Math.Floor(u * (1 << zoom)), (int)Math.Floor(v * (1 << zoom)), (int)Math.Floor(u * grid), (int)Math.Floor(v * grid));
        }

        [Fact]
        public void TheWholeWorldTileIsTheOnePictureOfLevelZero()
        {
            Assert.Equal(new[] { (0, 0) }, RadarGeometry.PicturesFor(0, 0, 0, 0));
        }

        [Theory]
        [InlineData(50.45, 30.52)]      // Kyiv
        [InlineData(40.71, -74.0)]      // New York
        [InlineData(-33.87, 151.21)]    // Sydney
        [InlineData(64.15, -21.94)]     // Reykjavik
        public void ATileAtTheFinestNativeZoomReadsExactlyTheOnePictureThatHoldsThePlace(double latitude, double longitude)
        {
            var (x, y, col, row) = place(latitude, longitude, 7, 16);

            var pictures = RadarGeometry.PicturesFor(2, 7, x, y);

            Assert.Equal(new[] { (col, row) }, pictures);
            // and the same place at the other levels' native zooms
            Assert.Equal(new[] { (place(latitude, longitude, 5, 4).Col, place(latitude, longitude, 5, 4).Row) }, RadarGeometry.PicturesFor(1, 5, place(latitude, longitude, 5, 4).TileX, place(latitude, longitude, 5, 4).TileY));
        }

        [Fact]
        public void TileAtZoomSevenOnAPictureEdgeStaysInItsOwnPicture()
        {
            // picture column 3 starts at tile x = 3 * 8 = 24 of zoom 7; at the native zoom a tile reads exactly its own 256 pixels
            Assert.Equal(new[] { (3, 2) }, RadarGeometry.PicturesFor(2, 7, 24, 16));
            Assert.Equal(new[] { (2, 2) }, RadarGeometry.PicturesFor(2, 7, 23, 16));
        }

        [Fact]
        public void ZoomedInPastTheNativeZoomATileOnAPictureEdgeAlsoReadsTheNeighbour()
        {
            // zoom 10: picture column 3 starts at tile x = 3 * 64 = 192; the interpolation reaches half a source pixel into column 2
            var pictures = RadarGeometry.PicturesFor(2, 10, 192, 70);
            Assert.Equal(new[] { (2, 1), (3, 1) }, pictures.OrderBy(p => p.Col));
            // in the middle of a picture there is only that picture
            Assert.Equal(new[] { (3, 1) }, RadarGeometry.PicturesFor(2, 10, 200, 70));
            // at a picture's corner: four pictures
            Assert.Equal(4, RadarGeometry.PicturesFor(2, 10, 192, 128).Count);
        }

        [Fact]
        public void TheWorldWrapsAroundInColumnsButNotInRows()
        {
            // the west edge reads the picture of the east edge too, the top row has no picture above it
            var west = RadarGeometry.PicturesFor(2, 10, 0, 0);
            Assert.Equal(new[] { (0, 0), (15, 0) }, west.OrderBy(p => p.Col));
            var east = RadarGeometry.PicturesFor(2, 10, 1023, 1023);
            Assert.Equal(new[] { (0, 15), (15, 15) }, east.OrderBy(p => p.Col));
        }

        [Fact]
        public void AZoomedOutTileReadsOneSourcePicture()
        {
            // zoom 4 on level 1 (native 5): each tile pixel averages 2 x 2 source pixels, a tile is a quarter of a picture
            Assert.Equal(new[] { (1, 1) }, RadarGeometry.PicturesFor(1, 4, 5, 6));
            Assert.Equal(new[] { (0, 0) }, RadarGeometry.PicturesFor(0, 2, 3, 3));
            var window = RadarGeometry.SourceWindow(1, 4, 5, 6);
            Assert.Equal((2560L, 3071L, 3072L, 3583L), window);
        }
    }
}
