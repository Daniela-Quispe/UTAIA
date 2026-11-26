<?php
/** Configure the UTA grading structure on the two existing synthetic courses. */
if (PHP_SAPI !== 'cli') { http_response_code(404); exit(1); }
define('CLI_SCRIPT', true);
$root = getenv('UTAIA_LMS_ROOT');
if (!$root) { fwrite(STDERR, "Falta la ruta del laboratorio.\n"); exit(1); }
require $root . '/config.php';
if ($CFG->wwwroot !== 'http://127.0.0.1:8080' || $CFG->dbname !== 'moodlev2') {
    fwrite(STDERR, "Se requiere el Moodle ficticio de UTAIA.\n");
    exit(1);
}
$CFG->noemailever = true;
require_once $CFG->libdir . '/gradelib.php';
require_once $CFG->dirroot . '/course/modlib.php';
require_once $CFG->dirroot . '/mod/assign/locallib.php';
require_once $CFG->dirroot . '/user/lib.php';
\core\session\manager::set_user(get_admin());

function set_category($courseid, $parentid, $name, $maximum, $weight) {
    $cat = grade_category::fetch(['courseid'=>$courseid,'parent'=>$parentid,'fullname'=>$name]);
    if (!$cat) {
        $cat = new grade_category(['courseid'=>$courseid,'parent'=>$parentid,'fullname'=>$name], false);
        $cat->aggregation = GRADE_AGGREGATE_WEIGHTED_MEAN;
        $cat->aggregateonlygraded = 1;
        $cat->insert('utaia_lab');
    }
    $cat->aggregation = GRADE_AGGREGATE_WEIGHTED_MEAN;
    $cat->aggregateonlygraded = 1;
    $cat->update('utaia_lab');
    $total = $cat->get_grade_item();
    $total->gradetype = GRADE_TYPE_VALUE;
    $total->grademin = 0;
    $total->grademax = $maximum;
    $total->aggregationcoef = $weight;
    $total->update('utaia_lab');
    return $cat;
}

function configure_assignment($course, $category, $name, $due, $existing = false) {
    global $DB;
    $assignment = $DB->get_record('assign',['course'=>$course->id,'name'=>$name]);
    $created = !$assignment;
    if (!$assignment) {
        if ($existing) throw new moodle_exception('invalidrecord');
        $module = $DB->get_field('modules','id',['name'=>'assign'],MUST_EXIST);
        $new = add_moduleinfo((object)[
            'modulename'=>'assign','module'=>$module,'course'=>$course->id,'section'=>1,'name'=>$name,
            'intro'=>'Evaluación ficticia con calificación docente en el laboratorio UTAIA.','introformat'=>FORMAT_PLAIN,
            'visible'=>1,'visibleoncoursepage'=>1,'groupmode'=>0,'groupingid'=>0,'grade'=>10,
            'teamsubmission'=>0,'submissiondrafts'=>0,'requiresubmissionstatement'=>0,'sendnotifications'=>0,
            'sendlatenotifications'=>0,'sendstudentnotifications'=>0,'requireallteammemberssubmit'=>0,'blindmarking'=>0,
            'markingworkflow'=>0,'markingallocation'=>0,'duedate'=>$due,'allowsubmissionsfromdate'=>$due-14*DAYSECS,
            'cutoffdate'=>0,'gradingduedate'=>0,'assignsubmission_onlinetext_enabled'=>1,'assignsubmission_file_enabled'=>0,
            'assignfeedback_comments_enabled'=>0,'completion'=>COMPLETION_TRACKING_MANUAL,'completionview'=>0
        ],$course);
        $assignment=$DB->get_record('assign',['id'=>$new->instance],'*',MUST_EXIST);
    }
    $item = grade_item::fetch(['courseid'=>$course->id,'itemtype'=>'mod','itemmodule'=>'assign','iteminstance'=>$assignment->id,'itemnumber'=>0]);
    if (!$item) throw new moodle_exception('invalidrecord');
    if ($created || (int)$item->categoryid !== (int)$category->id) {
        $item->set_parent($category->id,'utaia_lab');
        $item->aggregationcoef = 1;
        $item->update('utaia_lab');
    }
    return [$assignment,$created];
}

$fixture = [
    [1,'ACD','Examen 1',false], [1,'ACD','Examen 2',false],
    [1,'APE','Historias de usuario',true], [1,'APE','APE 2 · Prototipo y validación',false],
    [1,'AA','Práctica Scrum',true], [1,'AA','AA · Lectura e investigación',false],
    [2,'ACD','Examen 3',false], [2,'ACD','Examen 4',false],
    [2,'APE','Planificación del sprint',true], [2,'APE','APE 2 · Laboratorio de aplicación',false],
    [2,'AA','Retrospectiva',true], [2,'AA','AA · Informe autónomo',false],
];

foreach (['LAB-AGIL','LAB-ARQ'] as $slug) {
    $course = $DB->get_record('course',['shortname'=>$slug],'*',MUST_EXIST);
    $transaction = $DB->start_delegated_transaction();
    $rootCat = grade_category::fetch_course_category($course->id);
    $rootCat->aggregation = GRADE_AGGREGATE_WEIGHTED_MEAN;
    $rootCat->aggregateonlygraded = 1;
    $rootCat->update('utaia_lab');
    $courseTotal = $rootCat->get_grade_item();
    $courseTotal->grademax = 10;
    $courseTotal->grademin = 0;
    $courseTotal->update('utaia_lab');
    // The hidden legacy quiz has zero weight; expose the real aggregate for this synthetic course.
    grade_set_setting($course->id,'report_user_showtotalsifcontainhidden',GRADE_REPORT_SHOW_REAL_TOTAL_IF_CONTAINS_HIDDEN);
    $keep = [];
    foreach ([1=>'PRIMER PARCIAL',2=>'SEGUNDO PARCIAL'] as $part=>$label) {
        $parcial = set_category($course->id,$rootCat->id,$label,10,1);
        $keep[] = (int)$parcial->id;
        foreach (['ACD'=>[4,'ACD 40 %'],'APE'=>[3,'APE 30 %'],'AA'=>[3,'APRENDIZAJE AUTÓNOMO 30 %']] as $key=>$def) {
            $categories[$part][$key] = set_category($course->id,$parcial->id,$part.'P '.$def[1],$def[0],$def[0]);
        }
    }
    foreach ($fixture as $index=>[$part,$component,$name,$existing]) {
        $due = time() - (32 - $index*2)*DAYSECS;
        [$assignment,$created] = configure_assignment($course,$categories[$part][$component],$name,$due,$existing);
        if (!$created) continue;
        $cm = get_coursemodule_from_instance('assign',$assignment->id,$course->id,false,MUST_EXIST);
        $module = new assign(context_module::instance($cm->id),$cm,$course);
        for ($i=1; $i<=6; $i++) {
            $student = $DB->get_record('user',['username'=>'lab-est-'.$i,'mnethostid'=>$CFG->mnet_localhost_id],'*',MUST_EXIST);
            if ($i===3 && $index===9) continue;
            $submission = $module->get_user_submission($student->id,true);
            $DB->update_record('assign_submission',(object)['id'=>$submission->id,'status'=>ASSIGN_SUBMISSION_STATUS_SUBMITTED,
                'timemodified'=>$due-DAYSECS]);
            if ($i===2 && $index===11) continue;
            $record = $module->get_user_grade($student->id,true);
            $record->grade = round(10 * (.59 + (($i*3+$index*2)%8)*.052), 3);
            if (!$module->update_grade($record)) throw new moodle_exception('invalidrecord');
            (new completion_info($course))->update_state($cm,COMPLETION_COMPLETE,$student->id);
        }
    }
    foreach (grade_item::fetch_all(['courseid'=>$course->id]) ?: [] as $item) {
        if ($item->itemtype === 'course') continue;
        if (($item->itemtype === 'category' && !in_array((int)$item->iteminstance,$keep,true) &&
            (int)grade_category::fetch(['id'=>$item->iteminstance])->parent===(int)$rootCat->id) ||
            ($item->itemtype !== 'category' && (int)$item->categoryid===(int)$rootCat->id)) {
            $item->aggregationcoef = 0;
            $item->update('utaia_lab');
        }
    }
    $transaction->allow_commit();
    grade_regrade_final_grades($course->id);
    echo $slug . ' · estructura de parciales guardada.' . PHP_EOL;
}

$service = $DB->get_record('external_services',['shortname'=>'utaia_ro'],'*',MUST_EXIST);
$function = ['externalserviceid'=>$service->id,'functionname'=>'core_grades_get_grade_tree'];
if (!$DB->record_exists('external_services_functions',$function)) $DB->insert_record('external_services_functions',(object)$function);

$passwordFile = getenv('UTAIA_LMS_TEACHER_PASSWORD_FILE');
if ($passwordFile && is_file($passwordFile)) {
    $teacher = $DB->get_record('user',['username'=>'docente-lab','mnethostid'=>$CFG->mnet_localhost_id],'*',MUST_EXIST);
    if ($teacher->email !== 'docente-lab@utaia.demo') throw new moodle_exception('invalidrecord');
    $password = trim(file_get_contents($passwordFile));
    if (strlen($password)<20) throw new moodle_exception('invalidrequest');
    if (!validate_internal_user_password($teacher,$password))
        user_update_user((object)['id'=>$teacher->id,'password'=>$password],true,true);
    echo "Acceso docente del laboratorio actualizado.\n";
}
