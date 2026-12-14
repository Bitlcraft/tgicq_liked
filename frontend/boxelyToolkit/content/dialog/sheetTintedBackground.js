/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/dialog/sheetTintedBackground.js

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

 File Name:   sheetTintedBackground.js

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

var ourWindow; 
var sceneParams = null;
var parentScene = null;
var parentIsEmbedded = false;
var boxToOverlay = null; 
var boxToAlignSheet = null; 
var boundsTop =  9999999;
var boundsLeft = 9999999;
var boundsBottom = -1;
var boundsRight = -1;
var globalDockDifferenceY = 0; 
function initSheetDialog()
{
    ourWindow = scene.rootBox;
    sceneParams = scene.paramsDictionary;
    parentScene = scene.parentScene;
    try
    {
        parentScene = sceneParams.valueForKey("sceneBox");
        parentIsEmbedded = true;
    }
    catch (err)
    {
    }
    if(parentIsEmbedded)
    {
        boxToAlignSheet = parentScene;
    }
    else
    {
        boxToAlignSheet = parentScene.rootBox;
    }
    boxToOverlay = boxToAlignSheet;
    try
    {
        boxToOverlay = sceneParams.valueForKey("boxToOverlay");
    }
    catch (err)
    {
    }
    if(parentScene)
    {
        updateSceneDimensions();
        var backgroundPane = scene.getBoxById("backgroundPane");
        backgroundPane.setAttribute("doStartupAnimation", "true");
    }
}
function updateSceneDimensions()
{
    addToWindowBounds(boxToOverlay.screenY, boxToOverlay.screenX, boxToOverlay.boxHeight, boxToOverlay.boxWidth);
    fitToWindowBounds();
    adjustBackgroundPaneToBox(boxToOverlay);
}
function addToWindowBounds(screenY, screenX, height, width)
{
    if(boundsTop > screenY)
    {
        boundsTop = screenY;
    }
    if(boundsLeft > screenX)
    {
        boundsLeft = screenX;
    }
    if(boundsBottom < (screenY + height))
    {
        boundsBottom = screenY + height;
    }
    if(boundsRight < (screenX + width))
    {
        boundsRight = screenX + width;
    }
}
function fitToWindowBounds()
{
    scene.rootBox.top = boundsTop - globalDockDifferenceY;
    scene.rootBox.left = boundsLeft;
    scene.rootBox.minWidth = boundsRight - boundsLeft;
    scene.rootBox.minHeight = boundsBottom - boundsTop;
}
function adjustBackgroundPaneToBox(box)
{
    var backgroundPane = scene.getBoxById("backgroundPane");
    backgroundPane.width = box.boxWidth;
    backgroundPane.height = box.boxHeight;
    backgroundPane.top = (box.screenY - globalDockDifferenceY) - ourWindow.top;
    backgroundPane.left = box.screenX - ourWindow.left;
}
function onSheetClose()
{
    if(!closeTimer)
    {
        var event = shell.currentEvent;
        if (event)
            event.stopPropagation();
        performDelayedClose();
    }
}
var closeTimer = null;
function performDelayedClose()
{
    onClose();
    var backgroundPane = scene.getBoxById("backgroundPane");
    backgroundPane.removeAttribute("doStartupAnimation", false);
    closeTimer = shell.serviceManager.basics.timer;
    closeTimer.setForOffset(scene, "close", 125);
}
function onDestroyed()
{
    closeTimer = null;
}
function applyDialogParameters()
{
    var sCustomBGColor, sCustomBGOpacity;
    var params = scene.paramsDictionary;
    if(params)
    {
        var keys = params.allKeys();
        for(var i=0;i<keys.count;i++)
        {
            var key = keys.getValue(i);
            switch(key)
            {
                case "customBackgroundColor":
                    sCustomBGColor = params.valueForKey(key);
                    break;
                case "customBackgroundOpacity":
                    sCustomBGOpacity = params.valueForKey(key);
                    break;
            }
        }
        params = null;
    }
    if(sCustomBGColor)
    {
        scene.getBoxById("backgroundPane").setStyle("fill", sCustomBGColor);
    }
    if(sCustomBGOpacity)
    {
        scene.getBoxById("backgroundPane").setAttribute("displayOpacity", sCustomBGOpacity);
    }
    scene.layout();
}