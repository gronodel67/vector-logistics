<?php

namespace App\Http\Controllers;

use App\Leaderboard\LeaderboardModeration;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;

final class LeaderboardModerationWeb
{
    public function index(Request $request)
    {
        $input = $request->validate(['handle' => 'nullable|string|regex:/^[A-Za-z0-9_]{3,24}$/D']);
        $handle = strtolower($input['handle'] ?? '');
        $players = DB::table('profiles as p')->join('users as u', 'u.id', '=', 'p.user_id')->where('u.role', 'player')
            ->whereNull('u.closed_at')->leftJoinSub(LeaderboardModeration::activeBans(), 'ban', 'ban.user_id', '=', 'p.user_id');
        $players = $handle === '' ? $players->whereNotNull('ban.id')->orderByDesc('ban.id') : $players->where('p.handle', $handle);
        $players = $players->paginate(20, ['p.id', 'p.handle', 'p.display_name', 'ban.reason'])->withQueryString();

        return response()->view('editor.leaderboard', compact('handle', 'players'))->header('Cache-Control', 'private, no-store');
    }

    public function change(Request $request, LeaderboardModeration $moderation, string $profile)
    {
        $data = $request->validate(['action' => 'required|in:ban,lift', 'reason' => 'required|string|max:160']);
        $moderation->change($request->user(), $profile, $data['action'] === 'ban', $data['reason']);
        $handle = DB::table('profiles')->where('id', $profile)->value('handle');

        return redirect()->route('leaderboard.moderation.index', ['handle' => $handle, 'lang' => app()->getLocale()], 303)
            ->with('notice', __('leaderboard.moderation.saved'));
    }
}
