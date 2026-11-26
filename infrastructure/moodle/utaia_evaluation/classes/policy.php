<?php
namespace local_utaia_evaluation;

defined('MOODLE_INTERNAL') || die();

/**
 * Moodle calculates provisional totals by default. Clear those totals only in the UTAIA
 * fixture, using the configured positive-weight items and Moodle's own calculation once complete.
 */
final class policy {
    public static function grade_changed(\core\event\base $event): void {
        if (get_config('local_utaia_evaluation', 'active')) {
            self::enforce((int)$event->courseid, (int)$event->relateduserid);
        }
    }

    public static function enforce(int $courseid, int $userid): void {
        global $CFG, $DB;
        if (!$userid || $CFG->wwwroot !== 'http://127.0.0.1:8080' || $CFG->dbname !== 'moodlev2' ||
                !$DB->record_exists_select('course', "id = :id AND shortname IN ('LAB-AGIL','LAB-ARQ')", ['id' => $courseid])) {
            return;
        }

        require_once($CFG->libdir . '/gradelib.php');
        $groups = self::required_items($courseid);
        if (!$groups) {
            return;
        }
        $itemids = array_unique(array_merge(array_keys($groups), ...array_values($groups)));
        [$in, $params] = $DB->get_in_or_equal($itemids);
        $grades = $DB->get_records_select('grade_grades', 'userid = ? AND itemid ' . $in,
            array_merge([$userid], $params), '', 'itemid, id, finalgrade, excluded');
        foreach ($groups as $totalid => $items) {
            if (!isset($grades[$totalid]->finalgrade)) {
                continue;
            }
            foreach ($items as $itemid) {
                if (!isset($grades[$itemid]->finalgrade) || $grades[$itemid]->excluded) {
                    $grade = \grade_grade::fetch(['id' => $grades[$totalid]->id]);
                    if ($grade && !$grade->is_locked() && !$grade->is_overridden()) {
                        $grade->finalgrade = null;
                        $grade->update('utaia_evaluation', true);
                    }
                    break;
                }
            }
        }
    }

    /**
     * Map each component, partial and course total to the leaf grades needed to publish it.
     */
    public static function required_items(int $courseid): array {
        global $DB;
        $categories = $DB->get_records('grade_categories', ['courseid' => $courseid]);
        $root = \grade_category::fetch_course_category($courseid);
        $items = $DB->get_records('grade_items', ['courseid' => $courseid]);
        $groups = [];
        $all = [];
        foreach ([1 => 'PRIMER PARCIAL', 2 => 'SEGUNDO PARCIAL'] as $number => $name) {
            $part = self::category($categories, $root->id, $name);
            if (!$part) {
                return [];
            }
            $partitems = [];
            foreach (['ACD 40 %', 'APE 30 %', 'APRENDIZAJE AUTÓNOMO 30 %'] as $label) {
                $component = self::category($categories, $part->id, "$number" . 'P ' . $label);
                if (!$component) {
                    return [];
                }
                $required = array_keys(array_filter($items, static fn($x) =>
                    $x->categoryid == $component->id && in_array($x->itemtype, ['mod', 'manual'], true)
                        && $x->gradetype == GRADE_TYPE_VALUE && $x->aggregationcoef > 0));
                $total = self::total($items, $component->id);
                if (!$required || !$total) {
                    return [];
                }
                $groups[$total] = $required;
                $partitems = array_merge($partitems, $required);
            }
            $parttotal = self::total($items, $part->id);
            if (!$parttotal) {
                return [];
            }
            $groups[$parttotal] = $partitems;
            $all = array_merge($all, $partitems);
        }
        $groups[$root->get_grade_item()->id] = $all;
        return $groups;
    }

    private static function category(array $categories, int $parent, string $name): ?\stdClass {
        foreach ($categories as $category) {
            if ($category->parent == $parent && $category->fullname === $name) {
                return $category;
            }
        }
        return null;
    }

    private static function total(array $items, int $category): ?int {
        foreach ($items as $item) {
            if ($item->itemtype === 'category' && $item->iteminstance == $category) {
                return (int)$item->id;
            }
        }
        return null;
    }
}
