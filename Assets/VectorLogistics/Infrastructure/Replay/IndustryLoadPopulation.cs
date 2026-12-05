using System;
using System.Linq;
using VectorLogistics.Core;

namespace VectorLogistics.Infrastructure
{
    public static partial class IndustryLoadScenario
    {
        private sealed partial class Blueprint
        {
            private void Populate()
            {
                foreach (var house in houses)
                    state.Town.Houses.Add(new TownHouse { HouseId = house.Id, Coverage = new[] { 1000, 1000, 1000 },
                        LastFullDay = Enumerable.Repeat(state.Tick / config.DayTicks, 3).ToArray() });
                var occupants = houses.ToDictionary(h => h.Id, _ => 0);
                var industrial = mines.Values.Concat(lines.SelectMany(l => new[] { l.First, l.Final })).OrderBy(b => b.Id).ToArray();

                Building Home(CellPos preferred)
                {
                    return houses.Where(h => occupants[h.Id] < 10)
                        .OrderBy(h => CellPos.Distance(h.Access, preferred) * 4 + occupants[h.Id])
                        .ThenBy(h => h.Id).First();
                }

                void HouseWorker(Worker worker, TownWorker record, Building home)
                {
                    worker.HousingId = home.Id;
                    worker.BedSlot = occupants[home.Id]++;
                    worker.Task = WorkerTask.Idle;
                    worker.TargetId = 0;
                    worker.Motion = new Motion { Cell = home.Access };
                    state.Inventories.Single(i => i.Id == worker.InventoryId).Location = home.Access;
                    record.Residency = Residency.Permanent;
                }

                foreach (var worker in state.Workers)
                {
                    worker.Wage = config.Town.MarketWages[(int)Profession.Universal] * 2;
                    worker.Mood = config.Town.InitialMood;
                    HouseWorker(worker, state.Town.People.Single(p => p.WorkerId == worker.Id), Home(camp.Access));
                }
                foreach (var (profession, count, destinations) in new[] {
                    (Profession.Industrial, 108, industrial),
                    (Profession.Service, 120, services.ToArray()),
                    (Profession.Universal, 64, constructionSites.ToArray())
                })
                {
                    long wage = config.Town.MarketWages[(int)profession] * 2;
                    long placed = state.Tick;
                    var order = new RecruitmentOrder { Id = NextId(), AcceptedTick = placed - config.AgencyDelay,
                        Wage = wage, Interval = config.Town.BaseCandidateInterval, Profession = profession };
                    Pay(order.Id, count * config.AgencyFee, 7, order.AcceptedTick);
                    Pay(order.Id, count * config.HireShipping, 8, order.AcceptedTick);
                    for (int i = 0; i < count; i++)
                    {
                        var room = destinations[i % destinations.Length];
                        var worker = new Worker { Id = NextId(), Employed = true, EmployedSinceTick = placed, Wage = wage,
                            Profession = profession, Mood = config.Town.InitialMood };
                        var person = new TownWorker { WorkerId = worker.Id, OrderId = order.Id, PlacedTick = placed,
                            Employment = Employment.Employed, Presence = Presence.OnMap };
                        worker.InventoryId = Inventory(worker.Id, room.Access, 1).Id;
                        state.Workers.Add(worker);
                        state.Town.People.Add(person);
                        order.Seats.Add(new TownSeat { HouseId = camp.Id, Slot = i % 8,
                            CandidateTick = placed, WorkerId = worker.Id, Status = SeatStatus.Placed });
                        HouseWorker(worker, person, Home(room.Access));
                    }
                    state.Town.Recruitment.Add(order);
                }

                foreach (var empty in houses.Where(h => occupants[h.Id] == 0))
                {
                    var host = state.Workers.Where(w => occupants[w.HousingId] > 1 && w.BedSlot == occupants[w.HousingId] - 1)
                        .OrderBy(w => w.Profession == Profession.Universal ? 0 : 1)
                        .ThenBy(w => CellPos.Distance(w.Motion.Cell, empty.Access)).ThenBy(w => w.Id).First();
                    occupants[host.HousingId]--;
                    HouseWorker(host, state.Town.People.Single(p => p.WorkerId == host.Id), empty);
                }
                int households = config.Town.ResidentLimit - state.Workers.Count;
                foreach (var house in houses.OrderBy(h => h.Id))
                {
                    var census = state.Town.Houses.Single(h => h.HouseId == house.Id);
                    int beds = (int)config.Definition(house.Kind).Beds;
                    for (int slot = occupants[house.Id]; slot < beds && households > 0; slot++, households--)
                        census.ResidentSlots.Add(slot);
                    foreach (var group in census.ResidentSlots.Select((slot, index) => (slot, index)).GroupBy(s => s.index / config.Town.BusCapacity))
                    {
                        var arrived = new PassengerGroup { Id = NextId(), HouseId = house.Id, ReadyTick = state.Tick,
                            Stage = PassengerStage.Completed, Slots = group.Select(s => s.slot).ToList(),
                            Motion = new Motion { Cell = house.Access } };
                        state.Town.Passengers.Add(arrived);
                        Pay(arrived.Id, arrived.Slots.Count * config.Town.HouseholdShipping, 8);
                    }
                }
                if (households != 0) throw new InvalidOperationException("Load household capacity");
            }
        }
    }
}
