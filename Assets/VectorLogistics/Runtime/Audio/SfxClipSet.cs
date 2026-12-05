using System;
using UnityEngine;

namespace VectorLogistics.Runtime
{
    public enum SfxId
    {
        None,
        loading_jingle,
        ui_select,
        ui_open,
        ui_close,
        ui_confirm,
        ui_denied,
        ui_queue,
        ui_speed,
        plan_rotate,
        session_start,
        ui_save,
        ui_load,
        build_plan,
        build_cancel,
        order_paid,
        route_apply,
        people_order,
        people_cancel,
        repair_order,
        session_arrival,
        worker_pickup,
        worker_dropoff,
        build_start,
        build_frame,
        build_complete,
        build_remove,
        road_pullaway,
        road_brake,
        train_brake,
        train_coupler,
        order_arrival,
        cargo_load,
        cargo_unload,
        cargo_bulk,
        tipper_hydraulic,
        freight_lift,
        trade_complete,
        payroll,
        people_candidate,
        bus_door,
        people_depart,
        people_settle,
        step_gravel,
        step_road,
        worker_door,
        service_use,
        survey_complete,
        industry_start,
        industry_batch,
        alert_warning,
        alert_critical,
        alert_crisis,
        alert_strike,
        alert_accident,
        alert_clear,
        repair_done,
        tutorial_step,
        contract_goal,
        result_win,
        result_deadline,
        result_insolvency,
        rival_result,
        amb_thunder,
        build_work_loop,
        road_idle_loop,
        truck_move_loop,
        machine_move_loop,
        bus_move_loop,
        train_move_loop,
        mine_iron_loop,
        mine_coal_loop,
        logging_loop,
        sawmill_loop,
        furnace_loop,
        machinery_loop,
        oilfield_loop,
        refinery_loop,
        furniture_loop,
        chemical_loop,
        fire_loop,
        amb_wind,
        amb_forest,
        amb_water,
        amb_rain,
        amb_snow,
        ship_arrive,
        ship_depart,
        coke_loop,
        modules_loop,
        port_loop,
        power_loop,
        sea_loop,
        ship_engine_loop,
        wildlife_crow_call,
        wildlife_crow_takeoff,
        wildlife_crow_land,
        wildlife_deer_hoof,
        wildlife_deer_graze,
        wildlife_deer_alert,
    }

    public enum SfxBus { UI, Alert, World, Ambience }

    [Serializable]
    public sealed class SfxClipSet
    {
        public SfxId Id;
        public AudioClip[] Clips;
        public SfxBus Bus;
        public bool Loop;
        public float Near, Far, Repeat;
        public int Priority;

        public static bool LibraryOnly(SfxId id) => id is SfxId.ship_arrive or SfxId.ship_depart
            or SfxId.coke_loop or SfxId.modules_loop or SfxId.port_loop or SfxId.power_loop
            or SfxId.sea_loop or SfxId.ship_engine_loop;

        internal static bool IsWildlife(SfxId id) => WildlifeTakeCount(id) != 0;

        public static int WildlifeTakeCount(SfxId id) => id switch
        {
            SfxId.wildlife_crow_call or SfxId.wildlife_deer_hoof => 3,
            SfxId.wildlife_crow_takeoff or SfxId.wildlife_crow_land or
                SfxId.wildlife_deer_graze or SfxId.wildlife_deer_alert => 2,
            _ => 0
        };

        public static SfxClipSet Describe(SfxId id, AudioClip[] clips)
        {
            if (IsWildlife(id))
                return new SfxClipSet
                {
                    Id = id, Clips = clips, Bus = SfxBus.World,
                    Near = id == SfxId.wildlife_crow_call ? 8 : 4,
                    Far = id switch
                    {
                        SfxId.wildlife_crow_call => 42,
                        SfxId.wildlife_crow_takeoff or SfxId.wildlife_crow_land => 24,
                        _ => 18
                    }
                };
            string name = id.ToString();
            bool ambience = name.StartsWith("amb_", StringComparison.Ordinal);
            bool alert = name.StartsWith("alert_", StringComparison.Ordinal) || name.StartsWith("result_", StringComparison.Ordinal)
                || id is SfxId.people_depart or SfxId.rival_result;
            bool step = id is SfxId.step_gravel or SfxId.step_road;
            bool engine = id is SfxId.road_idle_loop or SfxId.truck_move_loop or SfxId.machine_move_loop
                or SfxId.bus_move_loop or SfxId.train_move_loop;
            bool loop = name.EndsWith("_loop", StringComparison.Ordinal) || ambience && id != SfxId.amb_thunder;
            bool world = loop && !ambience || step || id is SfxId.worker_pickup or SfxId.worker_dropoff
                or SfxId.worker_door or SfxId.build_start or SfxId.build_frame or SfxId.build_complete
                or SfxId.build_remove or SfxId.road_pullaway or SfxId.road_brake or SfxId.train_brake
                or SfxId.train_coupler or SfxId.cargo_load or SfxId.cargo_unload or SfxId.cargo_bulk
                or SfxId.tipper_hydraulic or SfxId.freight_lift or SfxId.bus_door or SfxId.service_use
                or SfxId.industry_start or SfxId.industry_batch or SfxId.repair_done;
            bool prominent = alert && id is not (SfxId.alert_warning or SfxId.alert_clear or SfxId.people_depart or SfxId.rival_result);
            return new SfxClipSet
            {
                Id = id, Clips = clips, Loop = loop,
                Bus = ambience ? SfxBus.Ambience : alert ? SfxBus.Alert : world ? SfxBus.World : SfxBus.UI,
                Near = step ? 4 : engine || loop ? 12 : 8,
                Far = step ? 20 : engine || loop ? 72 : 48,
                Repeat = step ? .18f : world ? .25f : alert ? .15f : .1f,
                Priority = name.StartsWith("result_", StringComparison.Ordinal) ? 5 : prominent ? 4 : world ? 1 : ambience ? 0 : 3
            };
        }
    }
}
