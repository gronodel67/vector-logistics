using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;

namespace VectorLogistics.Runtime
{
    public sealed partial class GameHost
    {
        private readonly List<CellPos> freightPoints = new List<CellPos>();
        public FreightCommandKind? FreightTool { get; private set; }
        private TransportMode freightMode;

        private SaveStore sessionWriter;
        private GameConfig writerConfiguration;

        private SaveStore CurrentSaveStore()
        {
            if(sessionWriter!=null && ReferenceEquals(writerConfiguration,Config))return sessionWriter;
            sessionWriter=new SaveStore(Path.Combine(dataRoot,"Saves"),Config);
            writerConfiguration=Config;
            return sessionWriter;
        }

        public void SetFreightTool(FreightCommandKind kind, TransportMode mode)
        {
            BuildTool = null;
            ResetFreightTool();
            FreightTool = kind;
            freightMode = mode;
            Ui.Close();
            Ui.Toast(L.Text("freight.hint." + kind));
        }

        public void ResetFreightTool()
        {
            touchPlacementCell = null;
            FreightTool = null;
            freightPoints.Clear();
            if (World != null) World.PreviewFreight(null, true);
        }

        private void PlaceFreight(CellPos cell, bool confirm)
        {
            var kind = FreightTool.Value;
            if (kind == FreightCommandKind.Siding)
            {
                World.PreviewFreight(new[] { cell }, true);
                Ui.PlacementHint(L.Text("freight.hint.Siding"));
                if (confirm)
                {
                    Submit(new GameCommand { Kind = CommandKind.Freight, Origin = cell, Freight = new FreightCommand { Kind = kind } });
                    ResetFreightTool();
                }
                return;
            }

            int count = kind == FreightCommandKind.Station ? 3 : 2;
            if (freightPoints.Count + 1 < count)
            {
                World.PreviewFreight(freightPoints.Count == 0 ? new[] { cell } : new[] { freightPoints[0], cell }, true);
                Ui.PlacementHint(L.Text(kind == FreightCommandKind.Station && freightPoints.Count == 1 ? "freight.roadAccess" : "freight.hint." + kind));
                if (confirm) { freightPoints.Add(cell); Audio.Feedback(SfxId.ui_select); }
                return;
            }

            var start = freightPoints[0];
            var command = new GameCommand { Kind = CommandKind.Freight, Freight = new FreightCommand { Kind = kind, Mode = freightMode } };
            if (kind == FreightCommandKind.Station)
            {
                command.Origin = start;
                command.Access = freightPoints[1];
                command.Cells.Add(cell);
            }
            else
            {
                command.Cells.Add(start);
                if (kind == FreightCommandKind.Track)
                {
                    while (!start.Equals(cell) && command.Cells.Count < 65)
                    {
                        if (start.X != cell.X) start.X += Math.Sign(cell.X - start.X);
                        else start.Y += Math.Sign(cell.Y - start.Y);
                        command.Cells.Add(start);
                    }
                }
                else command.Cells.Add(cell);
            }

            var result = Simulation.PreviewFreight(command, out long fee, out long boards, out long steel, out long work);
            World.PreviewFreight(kind == FreightCommandKind.Station ? new[] { command.Access, command.Origin, cell } : command.Cells.ToArray(), result == Reason.None,
                kind==FreightCommandKind.Station?Simulation.PreviewFreightFootprint(command):null);
            Ui.PlacementHint(result == Reason.None ? L.Text("freight.recipe", L.Money(fee), boards, steel, work) : L.Text("reason." + result));
            if(confirm&&result!=Reason.None)Audio.Feedback(SfxId.ui_denied,5);
            if (confirm && result == Reason.None)
            {
                Submit(command);
                ResetFreightTool();
            }
        }
    }
}
