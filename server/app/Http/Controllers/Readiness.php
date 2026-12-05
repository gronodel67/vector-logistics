<?php

namespace App\Http\Controllers;

use Illuminate\Support\Facades\DB;

final class Readiness
{
    public function __invoke()
    {
        try {
            $ok = DB::table('content_catalogue')->where('singleton', true)->exists() &&
                DB::table('jobs')->whereRaw('1 = 0')->count() === 0 &&
                is_writable(config('online.private_root'));
        } catch (\Throwable) {
            $ok = false;
        }

        return response()->json(['status' => $ok ? 'ready' : 'unavailable'], $ok ? 200 : 503)
            ->header('Cache-Control', 'no-store');
    }
}
