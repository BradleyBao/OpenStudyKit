from example import run_example

if __name__ == "__main__":
    run_example(2, {
        "focus": True,
        "minimize": True,
        "restore": True,
        "maximize": True,
        "fullScreen": True,
        "applicationName": True,
        "windowTitle": False,
    }, "Switch windows, minimize and restore, enter and exit maximize or full screen to see Window Activity events.")
