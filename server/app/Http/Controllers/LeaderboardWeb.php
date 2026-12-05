<?php

namespace App\Http\Controllers;

use App\Http\Middleware\BrowserAccount;
use App\Leaderboard\Attempts;
use App\Leaderboard\Leaderboard;
use Illuminate\Http\Request;
use Illuminate\Support\Str;
use Symfony\Component\HttpKernel\Exception\NotFoundHttpException;

final class LeaderboardWeb
{
    public function __construct(private readonly Leaderboard $board, private readonly Attempts $attempts) {}

    public function index(Request $request, string $locale)
    {
        app()->setLocale($locale);
        [$difficulty, $view, $section, $cursor] = LeaderboardApi::filters($request);
        $identity = BrowserAccount::identity($request);
        $enabled = Leaderboard::enabled();
        $member = $enabled && $identity?->email_verified_at;
        $guestTop = $enabled && $identity === null && $view === 'top';
        $data = null;
        $guestPublishing = false;
        $canWithdraw = false;
        if ($member) {
            $data = $this->board->page($identity->id, $difficulty, $view, $section, $cursor);
            $guestPublishing = $this->board->guestPublishing($identity->id);
            $canWithdraw = $data['me']['state'] === 'banned'
                ? Leaderboard::consent($identity->id) : $data['me']['state'] !== 'opted_out';
        } elseif ($guestTop) {
            $publicCursor = $request->validate(['publicCursor' => 'nullable|string|max:465'])['publicCursor'] ?? null;
            $data = $this->board->guestTop($difficulty, $publicCursor);
        }
        if (! $member || ($data['cursorStale'] ?? false)) $cursor = null;
        $base = "/$locale/leaderboard";
        $query = compact('difficulty', 'view', 'section', 'cursor');
        $login = $base.'/sign-in?'.http_build_query($query);

        return response()->view('leaderboard.index', compact('identity', 'enabled', 'data', 'base', 'query', 'login', 'guestTop', 'guestPublishing', 'canWithdraw'))
            ->header('Cache-Control', 'private, no-store');
    }

    public function profile(Request $request, string $locale, string $handle)
    {
        app()->setLocale($locale);
        [$difficulty, $view, $section, $cursor] = LeaderboardApi::filters($request);
        $base = "/$locale/leaderboard";
        $query = compact('difficulty', 'view', 'section', 'cursor');
        $back = $base.'?'.http_build_query($query);
        $row = $request->query('row');
        if (is_string($row) && Str::isUuid($row)) $back .= '#player-'.$row;
        $identity = BrowserAccount::identity($request);
        $data = null;
        $enabled = Leaderboard::enabled();
        if ($enabled && $identity?->email_verified_at) {
            try {
                $data = $this->board->profile($identity->id, $handle, $difficulty, true);
            } catch (NotFoundHttpException) {}
        }
        $login = $base.'/sign-in?'.http_build_query($query + ['player' => $handle]);

        return response()->view('leaderboard.profile', compact('identity', 'data', 'enabled', 'back', 'base', 'login'),
            $enabled && $identity?->email_verified_at && ! $data ? 404 : 200)->header('Cache-Control', 'private, no-store');
    }

    public function challenges(Request $request, string $locale)
    {
        app()->setLocale($locale);
        abort_unless(Leaderboard::enabled(), 503);
        [$difficulty] = LeaderboardApi::filters($request);
        $base = "/$locale/leaderboard";
        $data = $this->board->challenges($request->user()->id, $difficulty);

        return response()->view('leaderboard.challenges', compact('data', 'difficulty', 'base'))->header('Cache-Control', 'private, no-store');
    }

    public function signIn(Request $request, string $locale)
    {
        [$difficulty, $view, $section, $cursor] = LeaderboardApi::filters($request);
        $player = $request->query('player');
        $path = "/$locale/leaderboard";
        if (is_string($player) && preg_match('/^[a-z0-9_]{3,24}$/D', $player)) $path .= '/players/'.$player;
        $request->session()->put('leaderboard_return', $path.'?'.http_build_query(compact('difficulty', 'view', 'section', 'cursor')));

        return redirect('/account/login?lang='.$locale)->header('Cache-Control', 'private, no-store');
    }

    public function consent(Request $request, string $locale)
    {
        app()->setLocale($locale);
        [$difficulty, $view, $section] = LeaderboardApi::filters($request);
        $data = $request->validate(['enabled' => 'required|boolean']);
        $this->attempts->consent($request->user()->id, (bool) $data['enabled']);

        return redirect("/$locale/leaderboard?".http_build_query(compact('difficulty', 'view', 'section')))
            ->header('Cache-Control', 'private, no-store');
    }

    public function guestConsent(Request $request, string $locale)
    {
        app()->setLocale($locale);
        [$difficulty, $view, $section] = LeaderboardApi::filters($request);
        $data = $request->validate(['enabled' => 'required|boolean']);
        $publish = (bool) $data['enabled'];
        $this->board->guestConsent($request->user()->id, $publish);

        return redirect("/$locale/leaderboard?".http_build_query(compact('difficulty', 'view', 'section')).'#participation')
            ->with('leaderboard_guest_visibility_changed', true)
            ->with('notice', __('leaderboard.'.($publish ? 'guestPublished' : 'guestHidden')))
            ->header('Cache-Control', 'private, no-store');
    }

    public function avatar(Request $request, string $locale, string $profileId, string $avatarKey)
    {
        abort_unless(Leaderboard::enabled(), 503);

        return LeaderboardApi::image($this->board->avatar($request->user()->id, $profileId, $avatarKey));
    }
}
