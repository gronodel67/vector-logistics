<?php

namespace App\Http\Controllers;

use App\Accounts\SocialPolicy;
use App\Assistant\ChatProvider;
use App\Forum\ProfileActivity;
use Illuminate\Http\Request;
use Illuminate\Support\Str;
use Symfony\Component\HttpFoundation\ResponseHeaderBag;

final class PlayerPortal
{
    public function friends(Request $request, SocialApi $social)
    {
        $relations = $social->friends($request, portal: true)->getData(true);
        $blocks = $social->blocks($request, portal: true)->getData(true)['items'];

        return view('account.friends', compact('relations', 'blocks'));
    }

    public function players(Request $request, SocialApi $social)
    {
        $items = $request->filled('q') ? $social->players($request, portal: true)->getData(true)['items'] : null;

        return view('account.players', compact('items'));
    }

    public function profile(Request $request, SocialPolicy $policy, CommentApi $comments, ProfileActivity $activity, string $handle)
    {
        $player = $policy->byHandle($handle);
        $viewer = (int) $request->user()->id;
        abort_unless($policy->canView($viewer, $player, $player->profile_visibility), 404);
        $own = $viewer === (int) $player->user_id;
        $profile = SocialPolicy::card($player, portal: true) + [
            'bio' => $player->bio, 'about' => $player->about,
            'birthDate' => $own || $player->show_birth_date ? $player->birth_date : null,
            'website' => $player->website, 'canWrite' => $policy->canWrite($viewer, $player),
            'canSeeStatistics' => $policy->canView($viewer, $player, $player->statistics_visibility),
        ];
        $wall = $comments->index($request, $profile['id'], portal: true)->getData(true);
        $heatmap = config('online.features.forum') ? $activity->calendar($player->user_id) : null;

        return view('account.profile', compact('profile', 'own', 'wall', 'heatmap'));
    }

    public function statistics(Request $request, StatisticsApi $stats, ?string $id = null)
    {
        $report = ($id ? $stats->others($request, $id) : $stats->own($request))->getData(true);
        $filtered = $request->anyFilled(['days', 'from', 'to', 'difficulty', 'outcome', 'scenario', 'mode', 'q']);

        return view('account.statistics', compact('report', 'filtered'));
    }

    public function cloud(Request $request, CloudApi $cloud, ?string $id = null)
    {
        $slots = $cloud->slots($request)->getData(true);
        $versions = $id ? $cloud->versions($request, $id)->getData(true)['items'] : [];
        $newId = (string) Str::uuid();

        return view('account.cloud', compact('slots', 'versions', 'newId'));
    }

    public function download(Request $request, CloudApi $cloud, string $id, int $revision)
    {
        return $cloud->download($request, $id, $revision)->setContentDisposition(
            ResponseHeaderBag::DISPOSITION_ATTACHMENT,
            'vector-logistics-'.$id.'-r'.$revision.'.vlsave',
        );
    }

    public function assistant(Request $request, ChatProvider $provider)
    {
        $context = $request->validate(['article' => ['nullable', 'regex:/^[a-z0-9-]{1,100}$/D']])['article'] ?? null;
        $configured = $provider->configured(! config('online.ai.dedicated_worker'));

        return view('account.assistant', compact('context', 'configured'));
    }
}
