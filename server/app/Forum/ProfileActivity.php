<?php

namespace App\Forum;

use Carbon\CarbonImmutable;
use Illuminate\Support\Facades\DB;

final class ProfileActivity
{
    public function calendar(int $userId): array
    {
        $today = CarbonImmutable::today('UTC');
        $first = $today->subDays(364);
        $counts = DB::table('forum_public_posts')->where('user_id', $userId)
            ->where('published_at', '>=', $first)->where('published_at', '<', $today->addDay())
            ->selectRaw("(published_at AT TIME ZONE 'UTC')::date as day, count(*) as posts")
            ->groupBy('day')->pluck('posts', 'day');

        $weeks = [];
        for ($day = $first->startOfWeek(CarbonImmutable::MONDAY); $day <= $today; $day = $day->addDay()) {
            $date = $day->toDateString();
            $weeks[$day->startOfWeek(CarbonImmutable::MONDAY)->toDateString()][] = $day < $first ? null : [
                'date' => $date, 'label' => $day->locale(app()->getLocale())->isoFormat('LL'),
                'count' => (int) ($counts[$date] ?? 0),
            ];
        }

        return [
            'weeks' => $weeks, 'total' => $counts->sum(),
            'first' => $first->locale(app()->getLocale())->isoFormat('LL'),
            'last' => $today->locale(app()->getLocale())->isoFormat('LL'),
        ];
    }
}
