using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameUi
    {
        private void OpenSelectionHelp()
        {
            var state = host.State;
            var building = state?.Buildings.FirstOrDefault(b => b.Id == host.Selection);
            var vehicle = state?.Vehicles.FirstOrDefault(v => v.Id == host.Selection);
            if (vehicle != null)
            {
                if (vehicle.Kind == VehicleKind.Bus) OpenMaterial("help", "workers-town", "bus");
                else OpenMaterial("help", "road-route", "blocked");
                return;
            }
            if (building == null)
            {
                OpenMaterial("help", "diagnostics", "queue");
                return;
            }

            var article = building.Kind switch
            {
                BuildingKind.Camp => ("buildings", "camp"),
                BuildingKind.Warehouse => ("buildings", "warehouse"),
                BuildingKind.Bunkhouse => ("buildings", "bunkhouse"),
                BuildingKind.Road => ("buildings", "roads"),
                BuildingKind.Gate => ("buildings", "gate"),
                BuildingKind.RecoveryCache => ("buildings", "recovery"),
                BuildingKind.FreightStation => ("rail-network", "station"),
                BuildingKind.TrackWorks => ("rail-network", "rail"),
                BuildingKind.Residence => ("workers-town", "housing"),
                BuildingKind.Canteen or BuildingKind.Shop or BuildingKind.Clinic => ("workers-town", "services"),
                BuildingKind.Mine or BuildingKind.CoalMine or BuildingKind.LoggingCamp or BuildingKind.OilField => ("production", "extract"),
                BuildingKind.Steelworks or BuildingKind.Sawmill or BuildingKind.Refinery => ("production", "process"),
                BuildingKind.PartsPlant or BuildingKind.FurnitureFactory or BuildingKind.ChemicalPlant => ("production", "assembly"),
                _ => ("rail-network", "bridges")
            };
            OpenMaterial("help", article.Item1, article.Item2);
        }
    }
}
