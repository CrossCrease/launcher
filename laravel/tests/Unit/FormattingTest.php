<?php

use App\Support\Fmt;
use App\Support\Launcher;

it('reads periods and clocks like the game', function () {
    expect(Fmt::period(0))->toBe('1st')
        ->and(Fmt::period(3))->toBe('OT')
        ->and(Fmt::period(4))->toBe('OT2')
        ->and(Fmt::clock(33690))->toBe('18:43')
        ->and(Fmt::clock(300))->toBe('10.0');
});

it('accepts only a real CrossCrease.exe', function (string $path) {
    expect(Launcher::valid($path))->toBeNull();
})->with(['C:\\Windows\\System32\\cmd.exe', '"C:\\a" & calc "CrossCrease.exe', '']);

it('reads a result from the player\'s side', function () {
    $game = ['sides' => [['team' => 'A', 'players' => ['me'], 'score' => 2], ['team' => 'B', 'players' => ['you'], 'score' => 3]], 'overtime' => true];
    expect(Fmt::outcome($game, 'me')[0])->toBe('OTL')
        ->and(Fmt::outcome($game, 'you')[0])->toBe('W');
});
