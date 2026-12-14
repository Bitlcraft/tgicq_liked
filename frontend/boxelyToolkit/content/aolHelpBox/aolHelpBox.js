/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/aolHelpBox/aolHelpBox.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/
/***************************************************************************

 File Name:   aolHelpBox.js

****************************************************************************
C O P Y R I G H T   A N D   C O N F I D E N T I A L I T Y   N O T I C E
****************************************************************************

  Copyright (c) 2007 AOL, LLC.  All rights reserved.
  This software contains valuable confidential and proprietary
  information of AOL, LLC. and is subject to applicable licensing
  agreements.  Unauthorized reproduction, transmission or
  distribution of this file and its contents is a violation of
  applicable laws.

                      A O L    C O N F I D E N T I A L

***************************************************************************/

var gTimer = null;
function HideWindow()
{
    var box = scene.rootBox.getBoxByTag("aolHelpBox");
    var transition = null;
    if (box)
    {
        var snapshot1 = box.createSnapshot(false);
        box.attachSourceSnapshot(snapshot1);
        var snapshot2 = box.createSnapshot(true);
        if (snapshot1 && snapshot2)
        {
            transition = box.createTransition();
            if (transition)
            {
                transition.type = "dissolve";
                transition.duration = 250;
                transition.dynamicsType = "smoothSpline";
                transition.perform(snapshot1, snapshot2);
                transition = null;
            }
        }
        box.hidden = true;
        box.detachSourceSnapshot();
        snapshot1 = null;
        snapshot2 = null;
    }
}
function onPresented()
{
    if (scene.rootBox)
    {
        var anchorX = 0, anchorY = 0, workAreaWidth = 0, workAreaHeight = 0, anchorWidth = 0, anchorHeight = 0;
        var timeout = 2000; 
        var dict = scene.paramsDictionary;
        if (dict)
        {
            var keyList = dict.allKeys();
            var count   = keyList.count;
            for (var i = 0; i < count; ++i)
            {
                var key   = keyList.getValue(i);
                var value = dict.valueForKey(key);
                switch (key)
                {
                    case "anchorX":
                        anchorX = parseInt(value);
                        break;
                    case "anchorY":
                        anchorY = parseInt(value);
                        break;
                    case "workAreaWidth":
                        workAreaWidth = parseInt(value);
                        break;
                    case "workAreaHeight":
                        workAreaHeight = parseInt(value);
                        break;
                    case "anchorWidth":
                        anchorWidth = parseInt(value);
                        break;
                    case "anchorHeight":
                        anchorHeight = parseInt(value);
                        break;
                    case "value":
                        scene.rootBox.setAttribute("value", value);
                        break;
                    case "timeout":
                        timeout = parseInt(value);
                        break;
                }
            }
        }
        var x = anchorX;
        var y = anchorY + anchorHeight;
        scene.layout();
        var helpBoxWidth = scene.rootBox.boxWidth;
        var helpBoxHeight = scene.rootBox.boxHeight;
        if (y + helpBoxHeight > workAreaHeight)
        {
            y = anchorY - helpBoxHeight;
        }
        if (x + helpBoxWidth > workAreaWidth)
        {
            x = anchorX + anchorWidth - helpBoxWidth;
        }
        scene.rootBox.setStyle("left", x.toString());
        scene.rootBox.setStyle("top", y.toString());
        scene.rootBox.setStyle("opacity", "100%");
        try
        {
            gTimer = shell.serviceManager.basics.timer;
            if (gTimer)
            {
                var cbObject = new HelpBoxTimer();
                if (cbObject)
                {    
                    gTimer.setForOffset(cbObject, "onFireTimer", timeout);
                }
            }
        }
        catch (err)
        {
            gTimer = null;
        }
    }
    scene.paint();
}
function onClose()
{
    if (gTimer)
    {
        gTimer.cancel();
        gTimer = null;
    }
    HideWindow();
}
function bringParentSceneToFront()
{
    if (scene.parentScene && scene.parentScene.rootBox)
    {
        scene.parentScene.rootBox.bringToFront();
    }
}
function HelpBoxTimer()
{
    this.onFireTimer = onFireTimer;
    function onFireTimer()
    {
        scene.close();
    }
}