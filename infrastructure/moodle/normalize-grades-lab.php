<?php
/** Convert the stored numeric grades of the two existing UTAIA laboratory courses. */
if (PHP_SAPI !== 'cli') {
    http_response_code(404);
    exit(1);
}
define('CLI_SCRIPT', true);
$root = getenv('UTAIA_LMS_ROOT');
if (!$root) {
    throw new RuntimeException('Falta la ruta del laboratorio.');
}
require $root . '/config.php';
if ($CFG->wwwroot !== 'http://127.0.0.1:8080' || $CFG->dbname !== 'moodlev2' || $CFG->dbhost !== '127.0.0.1' ||
        (int)($CFG->dboptions['dbport'] ?? 0) !== 33308) {
    throw new RuntimeException('Esta migración requiere el Moodle ficticio de UTAIA.');
}
if (in_array('--check-site', $argv, true)) {
    exit(0);
}
require_once $CFG->libdir . '/gradelib.php';
require_once __DIR__ . '/utaia_evaluation/classes/policy.php';
\core\session\manager::set_user(get_admin());

/** Gradebook and module grades are stored independently in these fixtures. */
function scale_utaia_grade($grade, float $minimum, float $maximum): ?float {
    if ($grade === null) {
        return null;
    }
    if ((float)$grade < $minimum || (float)$grade > $maximum) {
        throw new RuntimeException('Se encontró una calificación fuera de su escala.');
    }
    return round(10 * ((float)$grade - $minimum) / ($maximum - $minimum), 5);
}

function rescale_utaia_assignment(grade_item $item): array {
    global $DB;
    if ($item->itemtype !== 'mod' || $item->itemmodule !== 'assign' || (int)$item->itemnumber !== 0 ||
            $item->gradetype != GRADE_TYPE_VALUE || $item->grademin != 0 || $item->grademax <= 0 ||
            $item->is_locked() || $item->multfactor != 1 || $item->plusfactor != 0) {
        throw new RuntimeException("El ítem #{$item->id} requiere revisión antes de cambiar su escala.");
    }
    $maximum = (float)$item->grademax;
    $assignment = $DB->get_record('assign', ['id' => $item->iteminstance, 'course' => $item->courseid], '*', MUST_EXIST);
    if ($assignment->grade != $maximum) {
        throw new RuntimeException("Las dos escalas actuales del ítem #{$item->id} difieren.");
    }
    $modulegrades = $DB->get_records('assign_grades', ['assignment' => $assignment->id]);
    $bookgrades = $DB->get_records('grade_grades', ['itemid' => $item->id]);
    $records = ['notas' => 0, 'ceros' => 0, 'pendientes' => 0, 'notasModulo' => 0];
    foreach ($modulegrades as $grade) {
        if ($grade->grade === null || (float)$grade->grade === -1.0) {
            continue;
        }
        $target = scale_utaia_grade($grade->grade, 0, $maximum);
        $DB->set_field('assign_grades', 'grade', $target, ['id' => $grade->id]);
        $records['notasModulo']++;
    }
    // Keep grading dates, exclusions, overrides and feedback. Some legacy rows exist only in the gradebook.
    foreach ($bookgrades as $grade) {
        if ($grade->rawgrade !== null && ((float)$grade->rawgrademax <= (float)$grade->rawgrademin ||
                $grade->rawscaleid !== null)) {
            throw new RuntimeException("No se reconoce la escala de origen de una nota del ítem #{$item->id}.");
        }
        $raw = scale_utaia_grade($grade->rawgrade, (float)$grade->rawgrademin, (float)$grade->rawgrademax);
        $final = scale_utaia_grade($grade->finalgrade, 0, $maximum);
        $DB->update_record('grade_grades', (object)[
            'id' => $grade->id, 'rawgrade' => $raw, 'finalgrade' => $final, 'rawgrademax' => 10, 'rawgrademin' => 0,
        ]);
        $records['notas'] += $final !== null ? 1 : 0;
        $records['ceros'] += $final === 0.0 ? 1 : 0;
        $records['pendientes'] += $final === null ? 1 : 0;
    }
    $DB->set_field('assign', 'grade', 10, ['id' => $assignment->id]);
    $item->grademax = 10;
    if (!$item->update('utaia_lab_rescale')) {
        throw new RuntimeException("No se pudo guardar la escala del ítem #{$item->id}.");
    }
    $item->force_regrading();
    return ['actividad' => $assignment->name, 'maximoAnterior' => $maximum, 'maximoActual' => 10] + $records;
}

$lock = \core\lock\lock_config::get_lock_factory('local_utaia_evaluation')->get_lock('rescale_lab', 10);
if (!$lock) {
    throw new RuntimeException('Ya existe una operación de evaluación en curso.');
}
try {
    $transaction = $DB->start_delegated_transaction();
    $results = [];
    foreach (['LAB-AGIL', 'LAB-ARQ'] as $code) {
        $course = $DB->get_record('course', ['shortname' => $code], '*', MUST_EXIST);
        $required = \local_utaia_evaluation\policy::required_items((int)$course->id);
        if (count($required) !== 9) {
            throw new RuntimeException("$code no tiene la estructura esperada de dos parciales.");
        }
        $all = grade_item::fetch_all(['courseid' => $course->id]);
        $courseitem = grade_item::fetch_course_item($course->id);
        $students = array_keys($DB->get_records('grade_grades', ['itemid' => $courseitem->id], '', 'userid'));
        $activities = [];
        foreach ($all as $item) {
            if (!in_array($item->itemtype, ['mod', 'manual'], true) || $item->gradetype != GRADE_TYPE_VALUE) {
                continue;
            }
            if ($item->grademax == 10 && $item->grademin == 0) {
                if ($item->itemmodule === 'assign' && $DB->get_field('assign', 'grade', ['id' => $item->iteminstance]) != 10) {
                    throw new RuntimeException("Las dos escalas del ítem #{$item->id} difieren.");
                }
                continue;
            }
            $activities[] = rescale_utaia_assignment($item);
        }
        if ($activities) {
            grade_set_setting($course->id, 'report_user_showweight', 1);
            if (grade_regrade_final_grades($course->id) !== true) {
                throw new RuntimeException("Moodle no pudo recalcular $code.");
            }
        }
        foreach ($students as $userid) {
            \local_utaia_evaluation\policy::enforce((int)$course->id, (int)$userid);
        }
        $results[] = ['curso' => $code, 'actividadesConvertidas' => $activities];
    }
    set_config('active', 1, 'local_utaia_evaluation');
    $transaction->allow_commit();
    echo json_encode($results, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_THROW_ON_ERROR) . PHP_EOL;
} finally {
    $lock->release();
}
