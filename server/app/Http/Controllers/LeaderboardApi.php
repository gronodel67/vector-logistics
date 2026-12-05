<?php

namespace App\Http\Controllers;

use App\Http\ApiErrors;
use App\Leaderboard\Attempts;
use App\Leaderboard\Leaderboard;
use Illuminate\Http\Request;
use Illuminate\Support\Str;

final class LeaderboardApi
{
    public function __construct(private readonly Leaderboard $board, private readonly Attempts $attempts) {}

    public static function filters(Request $request): array
    {
        $data = $request->validate([
            'difficulty' => 'sometimes|in:easy,normal,hard', 'view' => 'sometimes|in:top,friends,global',
            'section' => 'sometimes|in:ranked,unranked', 'cursor' => 'nullable|string|max:465',
        ]);
        $view = $data['view'] ?? 'top';

        return [$data['difficulty'] ?? 'normal', $view, $view === 'friends' ? ($data['section'] ?? 'ranked') : 'ranked',
            $view === 'global' ? null : ($data['cursor'] ?? null)];
    }

    public function index(Request $request)
    {
        $page = $this->board->page($request->user()->id, ...self::filters($request));
        if ($page['cursorStale']) throw new ApiErrors(409, 'cursor_stale', ['page' => $page]);

        return response()->json($page);
    }

    public function profile(Request $request, string $profileId)
    {
        [$difficulty] = self::filters($request);

        return response()->json($this->board->profile($request->user()->id, $profileId, $difficulty));
    }

    public function challenges(Request $request)
    {
        [$difficulty] = self::filters($request);

        return response()->json($this->board->challenges($request->user()->id, $difficulty));
    }

    public function avatar(Request $request, string $profileId, string $avatarKey)
    {
        return self::image($this->board->avatar($request->user()->id, $profileId, $avatarKey));
    }

    public static function image(string $bytes)
    {
        return response($bytes, 200, ['Content-Type' => 'image/png', 'Cache-Control' => 'private, no-store',
            'X-Content-Type-Options' => 'nosniff']);
    }

    public function participation(Request $request)
    {
        return response()->json(Leaderboard::snapshot(fn () => $this->board->participation($request->user()->id)));
    }

    public function consent(Request $request)
    {
        $data = $request->validate(['enabled' => 'required|boolean', 'consentVersion' => 'required|integer|in:1']);

        return response()->json($this->attempts->consent($request->user()->id, (bool) $data['enabled']));
    }

    public function issue(Request $request)
    {
        $data = $request->validate(['challengeId' => 'required|string|max:64', 'replaceAttemptId' => 'nullable|uuid']);
        return response()->json($this->attempts->issue($request->user()->id, $data['challengeId'], $data['replaceAttemptId'] ?? null), 201);
    }

    public function inspect(Request $request, string $attemptId)
    {
        return response()->json($this->attempts->inspect($request->user()->id, $attemptId));
    }

    public function upload(Request $request, string $attemptId)
    {
        $key = $request->header('Idempotency-Key', '');
        if (! Str::isUuid($key) || strtolower(trim(explode(';', $request->header('Content-Type', ''))[0])) !== 'application/octet-stream' ||
            ! in_array(strtolower($request->header('Content-Encoding', 'identity')), ['', 'identity'], true)) {
            throw new ApiErrors(422, 'invalid_data');
        }
        if ((int) $request->header('Content-Length', 0) > Attempts::MAX_BYTES) throw new ApiErrors(413, 'size_limit');
        $body = stream_get_contents($request->getContent(true), Attempts::MAX_BYTES + 1);
        if ($body === false || $body === '') throw new ApiErrors(422, 'invalid_data');
        if (strlen($body) > Attempts::MAX_BYTES) throw new ApiErrors(413, 'size_limit');
        if (! hash_equals(hash('sha256', $body), $request->header('X-Content-SHA256', ''))) throw new ApiErrors(422, 'invalid_data');
        $status = $this->attempts->upload($request->user()->id, $attemptId, strtolower($key), $body);

        return response()->json($status, in_array($status['state'], ['queued', 'verifying'], true) ? 202 : 200);
    }
}
