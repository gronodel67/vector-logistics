<?php

namespace App\Jobs;

use App\Assistant\ChatProvider;
use App\Assistant\Sources;
use App\Models\User;
use Illuminate\Contracts\Queue\ShouldBeEncrypted;
use Illuminate\Contracts\Queue\ShouldQueue;
use Illuminate\Foundation\Queue\Queueable;
use Illuminate\Support\Facades\Crypt;
use Illuminate\Support\Facades\DB;

final class AnswerHelpQuestion implements ShouldQueue, ShouldBeEncrypted
{
    use Queueable;

    public int $tries = 1;
    public int $timeout = 23;

    public function __construct(private string $id) {}

    public function handle(ChatProvider $provider, Sources $sources): void
    {
        if (! config('online.features.assistant') || ! $provider->configured()) {
            $this->finish('queued', 'search_only');
            return;
        }
        $input = DB::transaction(function () use ($provider) {
            DB::statement('SELECT pg_advisory_xact_lock(1876402)');
            $row = DB::table('assistant_requests')->where('id', $this->id)->where('state', 'queued')
                ->where('expires_at', '>', now())->lockForUpdate()->first();
            if (! $row) return null;
            $consent = DB::table('consents')->where(['user_id' => $row->user_id, 'purpose' => 'assistant', 'granted' => true])->exists();
            if (! $consent || ! User::whereKey($row->user_id)->whereNull('closed_at')->exists()) {
                $this->finish('queued', 'cancelled');
                return null;
            }
            $data = Crypt::decrypt($row->input);
            $day = now('UTC')->toDateString();
            $daily = DB::table('assistant_usage')->where('day', $day);
            $settings = config('online.ai');
            $tokens = $provider->upperTokens($data);
            $running = DB::table('assistant_requests')->where('state', 'running')->where('expires_at', '>', now())->count();
            $totals = (clone $daily)->selectRaw('count(*) AS calls, coalesce(sum(tokens),0) AS tokens, coalesce(sum(cost_micros),0) AS cost')->first();
            if ($running >= $settings['concurrency'] || $totals->calls >= $settings['daily_global'] ||
                $tokens > $settings['max_request_tokens'] ||
                $totals->tokens + $tokens > $settings['daily_tokens'] ||
                $totals->cost + $settings['call_cost'] > $settings['daily_cost'] ||
                $daily->where('user_id', $row->user_id)->count() >= $settings['daily_account']) {
                $this->finish('queued', 'search_only');
                return null;
            }
            if (! DB::table('assistant_usage')->insertOrIgnore([
                'request_id' => $row->id, 'user_id' => $row->user_id, 'day' => $day, 'tokens' => $tokens, 'cost_micros' => $settings['call_cost'],
            ])) return null;
            DB::table('assistant_requests')->where('id', $row->id)->update(['state' => 'running', 'input' => null]);

            return $data;
        });
        if ($input === null) return;

        $answer = $provider->ask($input);
        $text = $answer['answer'] ?? null;
        $ids = $answer['citations'] ?? null;
        if (! is_string($text) || trim($text) === '' || mb_strlen($text) > 1600 ||
            preg_match('/https?:\/\/|[\[\]<>\x60]|(?:\r?\n){2}/u', $text) ||
            substr_count($text, "\n") > 4 || ! is_array($ids) || count($ids) < 1 || count($ids) > 6 ||
            array_filter($ids, fn ($id) => ! is_string($id))) {
            $this->finish('running', 'search_only');
            return;
        }
        $byId = array_column($input['references'], null, 'id');
        if (array_diff($ids, array_keys($byId))) {
            $this->finish('running', 'search_only');
            return;
        }
        $citations = array_map(fn ($id) => $byId[$id], array_values(array_unique($ids)));
        foreach ($citations as $source) {
            if (! DB::table('published_locales')->where('revision_id', $source['revision'])->exists()) {
                $this->finish('running', 'search_only');
                return;
            }
        }
        $this->finish('running', 'answered', ['answer' => trim($text), 'sources' => $sources->links($citations)]);
    }

    public function failed(?\Throwable $error): void
    {
        $this->finish('queued', 'failed');
        $this->finish('running', 'failed');
    }

    private function finish(string $from, string $to, ?array $value = null): void
    {
        $patch = ['state' => $to, 'input' => null];
        if ($value !== null) $patch['result'] = Crypt::encrypt($value);
        DB::table('assistant_requests')->where('id', $this->id)->where('state', $from)->update($patch);
    }
}
