<?php
defined('MOODLE_INTERNAL') || die();

$observers = [
    ['eventname' => '\core\event\user_graded', 'callback' => '\local_utaia_evaluation\policy::grade_changed', 'internal' => false],
    ['eventname' => '\core\event\grade_deleted', 'callback' => '\local_utaia_evaluation\policy::grade_changed', 'internal' => false],
];
