<?php

namespace App\Support;

use Carbon\CarbonImmutable;
use Throwable;

/** Numbers, times and game words, written as the desktop launcher and the website write them. */
class Fmt
{
    public static function n(int|float|null $value, int $decimals = 0): string
    {
        return $value === null ? '–' : number_format((float) $value, $decimals);
    }

    public static function time(?string $iso): ?CarbonImmutable
    {
        if (! $iso) return null;
        try { return CarbonImmutable::parse($iso); } catch (Throwable) { return null; }
    }

    /** "3 h ago", "yesterday", "4 Dec". */
    public static function ago(?string $iso): string
    {
        $t = self::time($iso);
        if (! $t) return '';
        $s = max(0, now()->getTimestamp() - $t->getTimestamp());
        if ($s < 60) return 'just now';
        if ($s < 3600) return intdiv($s, 60).' min ago';
        if ($s < 86400) return intdiv($s, 3600).' h ago';
        if ($s < 172800) return '1 day ago';
        if ($s < 7 * 86400) return intdiv($s, 86400).' days ago';
        return $t->format('j M');
    }

    /** "36 min", "1 h 12 min" since a time. */
    public static function since(?string $iso): string
    {
        $t = self::time($iso);
        if (! $t) return '';
        $m = intdiv(max(0, now()->getTimestamp() - $t->getTimestamp()), 60);
        return $m < 60 ? $m.' min' : intdiv($m, 60).' h '.($m % 60).' min';
    }

    /** A period as the game names it: 0-based (1st, 2nd, 3rd, OT, OT2 …). */
    public static function period(int $p): string
    {
        return match (true) { $p === 0 => '1st', $p === 1 => '2nd', $p === 2 => '3rd', $p === 3 => 'OT', default => 'OT'.($p - 2) };
    }

    /** The game clock in ticks (30 a second): "12:59", "8.4". */
    public static function clock(int $ticks): string
    {
        $sec = intdiv($ticks, 30);
        return $sec < 60 ? $sec.'.'.(intdiv($ticks, 3) % 10) : intdiv($sec, 60).':'.str_pad((string) ($sec % 60), 2, '0', STR_PAD_LEFT);
    }

    public static function signed(int $v): string { return $v > 0 ? '+'.$v : (string) $v; }

    public static function pct(?float $v, int $d = 1): string { return $v === null ? '–' : rtrim(rtrim(number_format($v, $d), '0'), '.').'%'; }

    /** A finished game, from one player's side: ['W'|'L'|'OTL'|'–', colour class, score text]. */
    public static function outcome(array $r, ?string $player): array
    {
        $sides = $r['sides'] ?? [];
        $me = 0;
        foreach ($sides as $i => $side) {
            foreach ($side['players'] ?? [] as $p) {
                if ($player !== null && is_string($p) && strcasecmp($p, $player) === 0) $me = $i;
            }
        }
        $mine = $sides[$me] ?? [];
        $them = $sides[1 - $me] ?? [];
        $hasScore = isset($mine['score'], $them['score']);
        $extra = ! empty($r['overtime']) || ! empty($r['shootout']);
        if ($hasScore && $mine['score'] > $them['score']) return ['W', 'win', $mine['score'].' – '.$them['score'], $mine, $them];
        if ($hasScore && $mine['score'] < $them['score']) return [$extra ? 'OTL' : 'L', $extra ? 'otl' : 'loss', $mine['score'].' – '.$them['score'], $mine, $them];
        if (($r['outcome'] ?? '') === 'forfeit') return ! empty($mine['winner']) ? ['W', 'win', 'Forfeit', $mine, $them] : ['L', 'loss', 'Forfeit', $mine, $them];
        return ['–', 'none', 'No result', $mine, $them];
    }
}
