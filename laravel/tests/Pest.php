<?php

// Feature tests boot the app; unit tests do not.
pest()->extend(Tests\TestCase::class)->in('Feature');
