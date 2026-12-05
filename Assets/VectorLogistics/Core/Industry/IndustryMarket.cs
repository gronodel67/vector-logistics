using System;
using System.Collections.Generic;
using System.Linq;

namespace VectorLogistics.Core
{
    public static class IndustryMarket
    {
        public static int Pressure(IndustryConfig rules, MarketPressure record, long tick) =>
            (int)Math.Max(0, record.Value - (tick / rules.RecoveryTicks - record.Tick / rules.RecoveryTicks));

        public static long UnitPrice(IndustryConfig rules, Resource resource, int pressure)
        {
            int i = (int)resource;
            return rules.SaleBase[i] - (rules.SaleBase[i] - rules.SaleFloor[i]) * pressure / rules.PressureMax;
        }

        internal static CrisisQuote CrisisReceipt(EventState state, long tick)
        {
            long id = EventRules.CrisisId(state, tick);
            return id == 0 ? null : new CrisisQuote { EventId = id };
        }

        internal static int SaleFactor(GameConfig config, EventState state, long tick) =>
            EventRules.CrisisId(state, tick) != 0 ? config.Events.SaleFactor : 1000;

        private static long ScaleSale(long price, int factor) => checked(price * factor) / 1000;

        public static long NextPrice(GameConfig config, GameState state, Resource resource) =>
            ScaleSale(UnitPrice(config.Industry, resource, Pressure(config.Industry, state.Industry.Pressure[(int)resource], state.Tick)),
                SaleFactor(config, state.Events, state.Tick));

        public static IndustrySale QuoteSale(GameConfig config, GameState state, Resource resource, long quantity)
        {
            var rules = config.Industry;
            int pressure = Pressure(rules, state.Industry.Pressure[(int)resource], state.Tick);
            return QuoteSale(rules, resource, quantity, pressure, SaleFactor(config, state.Events, state.Tick));
        }

        internal static IndustrySale QuoteSale(IndustryConfig rules, Resource resource, long quantity, int pressure, int factor = 1000)
        {
            var price = new IndustrySale { Resource = resource, Quantity = quantity, PressureBefore = pressure,
                FirstPrice = ScaleSale(UnitPrice(rules, resource, pressure), factor) };
            for (long i = 0; i < quantity; i++)
            {
                price.LastPrice = ScaleSale(UnitPrice(rules, resource, pressure), factor);
                price.Amount = checked(price.Amount + price.LastPrice);
                pressure = Math.Min(rules.PressureMax, pressure + rules.PressurePerUnit);
                if (pressure == rules.PressureMax && i + 1 < quantity)
                {
                    price.LastPrice = ScaleSale(rules.SaleFloor[(int)resource], factor);
                    price.Amount = checked(price.Amount + (quantity - i - 1) * price.LastPrice);
                    break;
                }
            }
            price.PressureAfter = pressure;
            return price;
        }

        public static long ImportUnitPrice(GameConfig config, GameState state, Resource resource) =>
            ImportUnitPrice(config, state.Events, resource, state.Tick,
                Pressure(config.Industry, state.Industry.Pressure[(int)resource], state.Tick));

        internal static long ImportUnitPrice(GameConfig config, EventState state, Resource resource, long tick, int pressure)
        {
            long usual = resource == Resource.Boards || resource == Resource.Steel
                ? FixedMath.Ceil(checked(5 * UnitPrice(config.Industry, resource, pressure)), 4)
                : config.ImportPrices[(int)resource];
            return EventRules.CrisisId(state, tick) == 0 ? usual :
                FixedMath.Ceil(checked(usual * config.Events.ImportFactor), 1000);
        }

        public static MarketQuote QuoteOrder(GameConfig config, GameState state, IEnumerable<GoodsLine> goods)
        {
            long quantity = 0, price = 0;
            foreach (var line in goods)
            {
                quantity = checked(quantity + line.Quantity);
                price = checked(price + line.Quantity * ImportUnitPrice(config, state, line.Resource));
            }
            return new MarketQuote(price, checked(config.GoodsShippingBase + quantity * config.GoodsShippingUnit),
                checked(state.Tick + config.GoodsDelay));
        }
    }

    public sealed partial class Simulation
    {
        public static Reason SurveyStatus(GameState state, GameConfig config, long sectorId)
        {
            var deposit = state.Industry?.Deposits.FirstOrDefault(d => d.SectorId == sectorId);
            if (deposit == null) return Reason.SurveyUnavailable;
            if (deposit.Revealed || state.Industry.Surveys.Any(o => o.SectorId == sectorId)) return Reason.SurveyAlreadyOrdered;
            if (state.Industry.Surveys.Any(o => !o.Completed)) return Reason.SurveyInProgress;
            return state.Cash >= config.Industry.SurveyCost ? Reason.None : Reason.InsufficientCash;
        }

        internal static bool ValidIndustryPayload(GameCommand command)
        {
            var payload = command.Industry;
            if (payload == null) return command.Kind != CommandKind.Industry;
            return command.Kind == CommandKind.Industry && payload.Action == IndustryAction.Survey &&
                payload.SectorId >= 1 && payload.SectorId <= 16 && payload.MaximumCost == 0 ||
                command.Kind == CommandKind.OrderGoods && payload.Action == IndustryAction.OrderGoods &&
                payload.SectorId == 0 && payload.MaximumCost >= 0;
        }

        private Reason StartSurvey(GameCommand command, CommandReceipt receipt)
        {
            if (s.Industry == null) return Reason.InvalidCommand;
            long sectorId = command.Industry.SectorId;
            var status = SurveyStatus(s, config, sectorId);
            if (status == Reason.InsufficientCash) return CashRejected(receipt, config.Industry.SurveyCost);
            if (status != Reason.None) return status;
            var order = new SurveyOrder { Id = Id(), SectorId = sectorId, PaidTick = s.Tick,
                FinishTick = checked(s.Tick + config.Industry.SurveyTicks) };
            Debit(config.Industry.SurveyCost, 9, order.Id);
            s.Industry.Surveys.Add(order);
            receipt.CreatedIds.Add(order.Id);
            return Reason.None;
        }

        private void CompleteSurveys()
        {
            foreach (var order in s.Industry.Surveys.Where(o => !o.Completed && o.FinishTick <= s.Tick))
            {
                order.Completed = true;
                var deposit = s.Industry.Deposits.Single(d => d.SectorId == order.SectorId);
                deposit.Revealed = true;
                Event("SurveyComplete", deposit.Id);
            }
        }

        public static bool CanSell(GameConfig config, GameState state, Lot lot)
        {
            if (state.Industry == null) return lot.Origin == Origin.OwnProduced && lot.Resource == Resource.Steel;
            if (!TownRules.ResourceAllowed(state, lot.Resource) || config.Industry.SaleBase[(int)lot.Resource] <= 0 ||
                !IndustryRules.Own(state, lot)) return false;
            return ValidIndustrialInput(config,state,lot);
        }

        private long SellIndustry(Lot lot, long quantity)
        {
            if (!CanSell(config, s, lot) || lot.InventoryId != Gate.InventoryId || quantity <= 0 ||
                quantity > lot.Quantity - Reserved(lot.Id))
                throw new InvalidOperationException("ImportResaleForbidden");

            var sale = IndustryMarket.QuoteSale(config, s, lot.Resource, quantity);
            sale.Delivered = lot.Resource == s.Industry.Product ? quantity : 0;
            long delivered = checked(s.Delivered + sale.Delivered);
            var account = s.Resources[(int)lot.Resource];
            long exported = checked(account.Exported + quantity);
            _ = checked(s.Cash + sale.Amount);
            sale.Id = Id();
            sale.Tick = s.Tick;
            sale.Crisis = IndustryMarket.CrisisReceipt(s.Events, s.Tick);
            sale.LotId = lot.Id;
            sale.BatchId = lot.ProductionId;
            sale.IncomeId = Credit(sale.Amount, 4, sale.Id).Id;
            lot.Quantity -= quantity;
            if (lot.Quantity == 0) s.Lots.Remove(lot);
            s.Delivered = delivered;
            account.Exported = exported;
            var pressure = s.Industry.Pressure[(int)lot.Resource];
            pressure.Value = sale.PressureAfter;
            pressure.Tick = s.Tick;
            s.Industry.Sales.Add(sale);
            Event("TradeComplete", Gate.Id);
            return sale.Id;
        }
    }
}
