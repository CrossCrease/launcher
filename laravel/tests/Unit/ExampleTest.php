<?php

namespace Tests\Unit;

use App\Support\Fmt;
use App\Support\Launcher;
use PHPUnit\Framework\TestCase;

class ExampleTest extends TestCase
{
    public function test_periods_and_clocks_read_like_the_game(): void
    {
        $this->assertSame('1st', Fmt::period(0));
        $this->assertSame('OT', Fmt::period(3));
        $this->assertSame('OT2', Fmt::period(4));
        $this->assertSame('18:43', Fmt::clock(33690));
        $this->assertSame('10.0', Fmt::clock(300));
    }

    public function test_only_a_real_crosscrease_exe_is_accepted(): void
    {
        $this->assertNull(Launcher::valid('C:\\Windows\\System32\\cmd.exe'));
        $this->assertNull(Launcher::valid('"C:\\a" & calc "CrossCrease.exe'));
        $this->assertNull(Launcher::valid(''));
    }

    public function test_a_result_is_read_from_the_players_side(): void
    {
        $game = ['sides' => [['team' => 'A', 'players' => ['me'], 'score' => 2], ['team' => 'B', 'players' => ['you'], 'score' => 3]], 'overtime' => true];
        $this->assertSame('OTL', Fmt::outcome($game, 'me')[0]);
        $this->assertSame('W', Fmt::outcome($game, 'you')[0]);
    }
}
