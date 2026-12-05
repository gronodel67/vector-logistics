<?php

namespace App\Http\Controllers;

use App\Accounts\SocialPolicy;
use App\Content\Editorial;
use App\Http\ApiErrors;
use Carbon\CarbonImmutable;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Validation\Rule;

final class StatisticsApi
{
    public function __construct(private SocialPolicy $policy) {}

    public function submit(Request $request)
    {
        $data = $request->validate([
            'runId' => ['required', 'uuid'],
            'summaryVersion' => ['required', 'integer', 'in:1'],
            'consentVersion' => ['required', 'integer', 'in:1'],
            'ruleset' => ['required', Rule::in(config('online.rulesets'))],
            'presetId' => ['required', 'regex:/^[a-z0-9._-]{1,64}$/D'],
            'scenario' => ['nullable', 'regex:/^[a-z0-9._-]{1,64}$/D'],
            'mode' => ['required', 'in:solo,rival'],
            'result' => ['required', 'in:won,lost,unknown'],
            'reasonCode' => ['nullable', 'in:deadline,insolvency'],
            'lastTick' => ['required', 'integer', 'between:1,1000000000'],
            'dayTicks' => ['nullable', 'integer', 'between:1,1000000'],
            'finishedAt' => ['nullable', 'date_format:Y-m-d\TH:i:s\Z'],
            'displayName' => ['nullable', 'string', 'max:80', 'regex:/^[^\p{C}]+$/uD'],
            'difficulty' => ['nullable', 'in:easy,normal,hard'],
            'seed' => ['nullable', 'integer', 'between:0,4294967295'],
            'cash' => ['nullable', 'integer', 'between:-1000000000000,1000000000000'],
            'deliveryRevenue' => ['nullable', 'integer', 'between:0,1000000000000'],
            'delivery' => ['nullable', 'array:Boards,Steel,IronOre,Coal,Food,HouseholdGoods,Timber,CrudeOil,PetroleumProducts,MachineParts,Furniture,IndustrialChemicals'],
            'delivery.*' => ['integer', 'between:0,1000000000'],
        ]);
        if ($data['result'] !== 'lost' && isset($data['reasonCode'])) {
            throw new ApiErrors(422, 'invalid_data', ['fields' => ['reasonCode']]);
        }
        foreach (['lastTick', 'dayTicks', 'seed', 'cash', 'deliveryRevenue', 'summaryVersion', 'consentVersion'] as $name) {
            if (isset($data[$name])) $data[$name] = (int) $data[$name];
        }
        if (isset($data['delivery'])) {
            $data['delivery'] = array_map(fn ($value) => (int) $value, $data['delivery']);
            ksort($data['delivery']);
        }
        ksort($data);
        $data['runId'] = strtolower($data['runId']);
        $body = Editorial::encode($data);
        $fingerprint = hash('sha256', $body);
        $user = (int) $request->user()->id;

        return $this->policy->locked([$user], function () use ($data, $body, $fingerprint, $user) {
            $ids = ['user_id' => $user, 'run_id' => $data['runId']];
            $existing = DB::table('run_summaries')->where($ids)->first();
            if ($existing) {
                if (! hash_equals($existing->fingerprint, $fingerprint)) {
                    throw new ApiErrors(409, 'run_summary_conflict');
                }

                return response()->json(['runId' => $existing->run_id, 'receivedAt' => $this->date($existing->received_at)]);
            }
            $received = CarbonImmutable::now('UTC');
            $finished = isset($data['finishedAt']) ? CarbonImmutable::parse($data['finishedAt']) : null;
            $trusted = $finished && $finished->betweenIncluded(CarbonImmutable::parse('2026-01-01T00:00:00Z'), $received->addDays(2));
            DB::table('consents')->updateOrInsert(['user_id' => $user, 'purpose' => 'statistics'],
                ['version' => 1, 'granted' => true, 'changed_at' => $received]);
            DB::table('run_summaries')->insert($ids + [
                'fingerprint' => $fingerprint, 'summary' => $body, 'ruleset' => $data['ruleset'], 'preset_id' => $data['presetId'],
                'scenario' => $data['scenario'] ?? null, 'mode' => $data['mode'], 'result' => $data['result'],
                'difficulty' => $data['difficulty'] ?? null, 'display_name' => $data['displayName'] ?? null,
                'seed' => $data['seed'] ?? null, 'last_tick' => $data['lastTick'], 'day_ticks' => $data['dayTicks'] ?? null,
                'cash' => $data['cash'] ?? null, 'delivery_revenue' => $data['deliveryRevenue'] ?? null,
                'finished_at' => $finished, 'effective_at' => $trusted ? $finished : $received, 'received_at' => $received,
            ]);

            return response()->json(['runId' => $data['runId'], 'receivedAt' => $this->date($received)], 201);
        });
    }

    public function own(Request $request)
    {
        return $this->report($request, (int) $request->user()->id, true);
    }

    public function others(Request $request, string $id)
    {
        $viewer = (int) $request->user()->id;
        $subject = $this->policy->participant($id);
        abort_unless($this->policy->canView($viewer, $subject, $subject->statistics_visibility), 404);

        return $this->report($request, $subject->user_id, $viewer === (int) $subject->user_id);
    }

    private function report(Request $request, int $user, bool $owner)
    {
        $data = $request->validate([
            'days' => ['nullable', 'integer', 'in:7,30,90'],
            'from' => ['nullable', 'date_format:Y-m-d'],
            'to' => ['nullable', 'date_format:Y-m-d', Rule::when($request->filled('from'), 'after_or_equal:from')],
            'asOf' => ['nullable', 'date_format:Y-m-d\TH:i:s\Z'],
            'timezone' => ['nullable', 'timezone:all'],
            'interval' => ['nullable', 'in:day,week'],
            'difficulty' => ['nullable', 'in:easy,normal,hard'],
            'outcome' => ['nullable', 'in:won,lost,unknown'],
            'scenario' => ['nullable', 'regex:/^[a-z0-9._-]{1,64}$/D'],
            'mode' => ['nullable', 'in:solo,rival'],
            'cargo' => ['nullable', 'regex:/^[A-Za-z]{1,30}$/D'],
            'q' => ['nullable', 'string', 'max:80'],
        ]);
        $zone = $data['timezone'] ?? 'UTC';
        $interval = $data['interval'] ?? 'day';
        $now = CarbonImmutable::now('UTC')->startOfSecond();
        // Include all records received within this second so paging uses the same visibility boundary.
        $asOf = isset($data['asOf']) ? min(CarbonImmutable::parse($data['asOf']), $now) : $now;
        $sample = DB::table('run_summaries')->where('user_id', $user)->where('received_at', '<', $asOf->addSecond());
        if (isset($data['from'])) $sample->where('effective_at', '>=', CarbonImmutable::parse($data['from'], $zone)->utc());
        if (isset($data['to'])) $sample->where('effective_at', '<', CarbonImmutable::parse($data['to'], $zone)->addDay()->utc());
        if (isset($data['days'])) $sample->where('effective_at', '>=', $asOf->setTimezone($zone)->startOfDay()->subDays($data['days'] - 1)->utc());
        foreach (['difficulty' => 'difficulty', 'outcome' => 'result', 'scenario' => 'scenario', 'mode' => 'mode'] as $name => $column) {
            if (isset($data[$name])) $sample->where($column, $data[$name]);
        }
        if ($owner && ! empty($data['q'])) {
            $term = '%'.strtr(mb_strtolower($data['q']), ['!' => '!!', '%' => '!%', '_' => '!_']).'%';
            $sample->where(fn ($query) => $query->whereRaw("lower(coalesce(display_name, '') || ' ' || coalesce(scenario, '')) LIKE ? ESCAPE '!'", [$term])
                ->orWhereRaw('seed::text = ?', [$data['q']]));
        }

        return DB::transaction(function () use ($sample, $zone, $interval, $owner, $asOf, $data) {
            DB::statement('SET TRANSACTION ISOLATION LEVEL REPEATABLE READ');
            $totals = (clone $sample)->selectRaw("count(*) AS contracts, count(*) FILTER (WHERE result='won') AS won,
                count(*) FILTER (WHERE result='lost') AS lost, percentile_cont(0.5) WITHIN GROUP (ORDER BY last_tick) AS median_ticks,
                percentile_cont(0.5) WITHIN GROUP (ORDER BY last_tick::numeric / nullif(day_ticks, 0)) AS median_days")->first();
            $days = (clone $sample)->selectRaw("date_trunc(?::text, timezone(?::text, effective_at))::date AS period,
                count(*) FILTER (WHERE result='won') AS won, count(*) FILTER (WHERE result='lost') AS lost,
                count(*) FILTER (WHERE result='unknown') AS unknown", [$interval, $zone])
                ->groupBy('period')->orderBy('period')->get();
            $cargo = (clone $sample)->crossJoin(DB::raw("LATERAL jsonb_each_text(CASE WHEN jsonb_typeof(summary->'delivery') = 'object'
                THEN summary->'delivery' ELSE '{}'::jsonb END) AS freight(kind, quantity)"));
            if (isset($data['cargo'])) $cargo->where('freight.kind', $data['cargo']);
            $delivery = $cargo->selectRaw("freight.kind, 'game_unit' AS unit, sum(freight.quantity::bigint)::bigint AS quantity")
                ->groupBy('freight.kind')->orderBy('freight.kind')->get();
            $finance = (clone $sample)->selectRaw("ruleset, 'vectar_cents' AS unit, avg(cash) AS average_cash, sum(delivery_revenue)::bigint AS delivery_revenue")
                ->groupBy('ruleset')->orderBy('ruleset')->get();
            $known = $totals->won + $totals->lost;
            $result = ['asOf' => $this->date($asOf), 'timezone' => $zone, 'interval' => $interval, 'contracts' => $totals->contracts,
                'won' => $totals->won, 'lost' => $totals->lost, 'winRate' => $known ? $totals->won / $known : null,
                'medianTicks' => $totals->median_ticks === null ? null : (float) $totals->median_ticks,
                'medianDays' => $totals->median_days === null ? null : (float) $totals->median_days,
                'outcomes' => $days, 'delivery' => $delivery, 'finance' => $finance,
                'source' => 'client_summary'];
            if ($owner) {
                $page = (clone $sample)->orderByDesc('effective_at')->orderByDesc('id')->cursorPaginate(20);
                $result['items'] = $page->getCollection()->map(fn ($row) => [
                    'summary' => json_decode($row->summary, true, flags: JSON_THROW_ON_ERROR),
                    'receivedAt' => $this->date($row->received_at), 'effectiveAt' => $this->date($row->effective_at),
                    'effectiveLocalDate' => CarbonImmutable::parse($row->effective_at)->setTimezone($zone)->toDateString(),
                ]);
                $result['nextCursor'] = $page->nextCursor()?->encode();
            }

            return response()->json($result);
        });
    }

    private function date(mixed $value): string
    {
        return CarbonImmutable::parse($value)->utc()->toIso8601ZuluString();
    }
}
