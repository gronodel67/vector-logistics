using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using VectorLogistics.Core;
using VectorLogistics.Infrastructure;
namespace VectorLogistics.Editor
{
    public static class BenchmarkCli
    {
        public static void ExportScenarios()
        {
            try{Directory.CreateDirectory("out/M0/evidence/scenarios");foreach(string scenario in new[]{"win","deadline","insolvency","endurance"}){var driver=new ScenarioDriver(PresetCatalog.Get(scenario=="endurance"?"m0-endurance-v2":"m0-test-v2"),20261101,scenario);while(driver.Simulation.Result==Outcome.Running&&driver.Simulation.CurrentTick<18000)driver.Step();ReplayStore.Write("out/M0/evidence/scenarios/"+scenario+".json",driver.Recording);}EditorApplication.Exit(0);}catch(Exception e){Debug.LogException(e);EditorApplication.Exit(1);}
        }
    }
}
