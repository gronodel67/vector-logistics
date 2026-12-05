<?php

namespace App\Http\Controllers;

use App\Cloud\CloudStore;
use App\Cloud\SaveEnvelope;
use App\Content\Editorial;
use App\Http\ApiErrors;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Validator;
use Illuminate\Validation\Rule;

final class CloudApi
{
    public function __construct(private CloudStore $store) {}

    public function slots(Request $request)
    {
        $user = (int) $request->user()->id;
        $query = DB::table('cloud_slots as s')->join('cloud_versions as v', function ($join) {
            $join->on('v.slot_id', '=', 's.id')->on('v.revision', '=', 's.current_revision');
        })->where('s.user_id', $user)->where(fn ($q) => $q->whereNull('s.deleted_at')->orWhere('s.deleted_at', '>', now()->subDays(14)))
            ->select('v.*', 's.id as order_slot', 's.updated_at as order_date')->orderByDesc('order_date')->orderBy('order_slot');
        $page = $query->cursorPaginate(20);

        return response()->json(['items' => $page->getCollection()->map($this->store->view(...)),
            'nextCursor' => $page->nextCursor()?->encode(), 'quota' => $this->store->usage($user)]);
    }

    public function versions(Request $request, string $id)
    {
        $slot = $this->store->own($request->user()->id, $id);
        abort_unless($slot, 404);
        $rows = DB::table('cloud_versions')->where('slot_id', $id)
            ->where(fn ($q) => $q->where('revision', $slot->current_revision)->orWhere('created_at', '>', now()->subDays(30)))
            ->orderByDesc('revision')->limit(4)->get();

        return response()->json(['items' => $rows->map($this->store->view(...)), 'nextCursor' => null]);
    }

    public function upload(Request $request, string $id)
    {
        $id = strtolower($id);
        $user = (int) $request->user()->id;
        if ($request->headers->get('Content-Type') !== 'application/octet-stream' ||
            ! in_array($request->headers->get('Content-Encoding', 'identity'), ['identity'], true)) {
            throw new ApiErrors(422, 'cloud_content_type');
        }
        $length = $request->headers->get('Content-Length');
        if (! is_string($length) || ! ctype_digit($length)) throw new ApiErrors(422, 'save_length_invalid');
        $length = (int) $length;
        if ($length > SaveEnvelope::MAX_REQUEST) throw new ApiErrors(413, 'size_limit');
        if ($length <= SaveEnvelope::HEADER) throw new ApiErrors(422, 'save_length_invalid');
        $hash = strtolower($request->headers->get('X-Content-SHA256', ''));
        if (! preg_match('/^[a-f0-9]{64}$/D', $hash)) throw new ApiErrors(422, 'save_checksum_mismatch');
        $key = $request->headers->get('Idempotency-Key', '');
        if (! preg_match('/^[A-Za-z0-9._-]{8,128}$/D', $key)) throw new ApiErrors(428, 'idempotency_key_required');
        $match = $request->headers->get('If-Match');
        $none = $request->headers->get('If-None-Match');
        if (($match === null && $none !== '*') || ($match !== null && ($none !== null || ! preg_match('/^"r[1-9][0-9]{0,17}-(?:[a-f0-9]{64}|deleted)"$/D', $match)))) {
            throw new ApiErrors(428, 'cloud_precondition_required');
        }
        $metadata = $this->metadata($request);
        ksort($metadata);
        $fingerprint = hash('sha256', Editorial::encode([$hash, $length, $metadata, $match, $none]));
        $op = 'PUT /cloud/slots/'.$id;
        $previous = $this->store->previous($user, $op, $key, $fingerprint);
        if ($previous !== null) {
            $source = $request->getContent(true);
            try {
                SaveEnvelope::receive($source, null, $length, $hash);
            } finally {
                fclose($source);
            }
            [$status, $result] = $previous;

            return response()->json($result, $status)->header('ETag', $result['etag']);
        }
        $directory = $this->store->directory();
        $available = @disk_free_space($directory);
        $capacity = @disk_total_space($directory);
        if ($available === false || $capacity === false || $available - $length < $capacity * 0.1) {
            throw new ApiErrors(503, 'cloud_storage_unavailable');
        }

        $reservation = $this->store->reserve($user, $length);
        $tmp = $this->store->path($reservation).'.part';
        try {
            $source = $request->getContent(true);
            try {
                $format = SaveEnvelope::receive($source, $tmp, $length, $hash);
            } finally {
                fclose($source);
            }
            [$status, $result] = $this->store->install($user, $id, $key, $fingerprint, $reservation, $tmp,
                $length, $hash, $format, $metadata, $match, $none === '*');

            return response()->json($result, $status)->header('ETag', $result['etag']);
        } finally {
            if (is_file($tmp)) @unlink($tmp);
            $this->store->release($reservation);
        }
    }

    public function download(Request $request, string $id, int $revision)
    {
        $slot = $this->store->own($request->user()->id, $id);
        abort_unless($slot, 404);
        $version = $this->store->version($id, $revision);
        abort_unless($version?->object_path &&
            ($slot->current_revision == $revision || CarbonRecent::within($version->created_at, 30)), 404);
        $path = $this->store->path($version->object_path);
        abort_unless(is_file($path), 404);

        return response()->file($path, ['Content-Type' => 'application/octet-stream', 'Content-Length' => $version->bytes,
            'ETag' => $version->etag, 'X-Content-SHA256' => $version->sha256, 'Cache-Control' => 'no-store']);
    }

    public function delete(Request $request, string $id)
    {
        $metadata = $this->store->change($request->user()->id, strtolower($id), $this->match($request), null);

        return response()->json($metadata)->header('ETag', $metadata['etag']);
    }

    public function restore(Request $request, string $id)
    {
        $revision = (int) $request->validate(['revision' => ['required', 'integer', 'min:1']])['revision'];
        $metadata = $this->store->change($request->user()->id, strtolower($id), $this->match($request), $revision);

        return response()->json($metadata)->header('ETag', $metadata['etag']);
    }

    private function match(Request $request): string
    {
        $match = $request->headers->get('If-Match', '');
        if (! preg_match('/^"r[1-9][0-9]{0,17}-(?:[a-f0-9]{64}|deleted)"$/D', $match)) {
            throw new ApiErrors(428, 'cloud_precondition_required');
        }

        return $match;
    }

    private function metadata(Request $request): array
    {
        $value = $request->headers->get('X-VL-Slot-Metadata', '');
        if (! preg_match('/^[A-Za-z0-9_-]{1,2048}$/D', $value)) throw new ApiErrors(422, 'cloud_metadata_invalid');
        $decoded = base64_decode(strtr($value, '-_', '+/'), true);
        $data = $decoded === false ? null : json_decode($decoded, true, 6);
        if (! is_array($data)) throw new ApiErrors(422, 'cloud_metadata_invalid');

        return Validator::make($data, [
            'displayName' => ['required', 'string', 'max:32', 'regex:/^[^\p{C}]+$/uD'],
            'runId' => ['nullable', 'uuid'], 'lastTick' => ['required', 'integer', 'between:0,1000000000'],
            'ruleset' => ['required', Rule::in(config('online.rulesets'))],
            'clientBuild' => ['required', 'regex:/^[a-zA-Z0-9._-]{1,90}$/D'],
        ])->validate();
    }
}

final class CarbonRecent
{
    public static function within(string $time, int $days): bool
    {
        return \Carbon\CarbonImmutable::parse($time)->gt(now()->subDays($days));
    }
}
