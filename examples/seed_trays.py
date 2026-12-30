"""Add illustrative tray families to a clean 1.1 catalog, without schema changes."""
import sqlite3

categories = dict(SHEET="Листовые лотки", LADDER="Лестничные лотки", WIRE="Проволочные лотки",
                  FIT="Фасонные элементы", SUPPORT="Монтажные конструкции")
parts = dict(straight="Прямой", elbow_h="Отвод 90°", elbow_h45="Отвод 45°",
             elbow_v_up="Подъём", elbow_v_down="Спуск", tee_h="Тройник DPT",
             cross="Крестовина", console_wall="Консоль", cover="Крышка")
fields = dict(TRAY_GEN_TYPE="Генератор", TRAY_TYPE="Тип", TRAY_W="Ширина", TRAY_H="Высота",
              TRAY_L="Длина", TRAY_R="Радиус", TRAY_WALL="Стенка", TRAY_COAT="Покрытие",
              TRAY_SERIES="Серия", TRAY_ANGLE="Угол", TRAY_SIZE="Размер",
              DEVICE_Name="Наименование", DEVICE_Code="Артикул", DEVICE_Manufacturer="Изготовитель")
tags = dict(TRAY_GEN_TYPE="TRAY_GenType", TRAY_L="TRAY_Length", TRAY_SIZE="TRAY_Size")

with sqlite3.connect("BDNEW_ZCAD_v2.sqlite") as db:
    db.execute("PRAGMA foreign_keys=ON")

    def add(table, *values):
        return db.execute(f"INSERT INTO {table} VALUES(NULL,{','.join('?' for _ in values)})", values).lastrowid

    template = add("CadTemplates", "CableTray3D", "3D КНС", "Device", None, "CableTray3D", "Демонстрационные данные")
    root = add("Categories", None, "KNS", "Кабеленесущие системы (КНС)", template, 40)
    groups = {k: add("Categories", root, "KNS_"+k, v, template, i) for i, (k, v) in enumerate(categories.items())}
    params = []
    for i, (key, name) in enumerate(fields.items()):
        unit = "°" if key == "TRAY_ANGLE" else "мм" if key in "TRAY_W TRAY_H TRAY_L TRAY_R TRAY_WALL".split() else ""
        pid = add("Parameters", key, name, unit, "float" if unit else "string", None, "")
        params.append(pid)
        add("TemplateParameters", template, pid, tags.get(key, key), "", "", i, 1)
        for group in groups.values():
            add("CategoryParameters", group, pid, 1, i)

    for make, series, kind, coat, w, h, length in [
        ("ДКС", "S5", "SHEET", "HDZ", 200, 80, 3000),
        ("EKF", "EKF Demo", "LADDER", "ZL", 300, 100, 3000),
        ("IEK", "IEK Demo", "WIRE", "Сендзимир", 100, 50, 2000)
    ]:
        ids = {}
        for i, (part, label) in enumerate(parts.items()):
            group = kind if part in ("straight", "cover") else "SUPPORT" if part == "console_wall" else "FIT"
            if group not in ids:
                ids[group] = add("Series", groups[group], series+"_"+group, series, make, template, 10)
            size = f"{w}×{h}"
            code = f"DEMO-{series.split()[0]}-{i+1}"
            name = f"{label} {series} {size}"
            did = add("Devices", groups[group], ids[group], None, code, name, make, series, "шт", i)
            values = [part.removesuffix("45"), kind, w, h, length if part in ("straight", "cover") else 0,
                      100, 1, coat, series, 45 if part.endswith("45") else 90, size, name, code, make]
            for pid, value in zip(params, values, strict=True):
                number = isinstance(value, int)
                add("DeviceParameters", did, pid, None, value if number else None, None if number else value, None, None)
