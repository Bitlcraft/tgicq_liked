/***************************************************************************

 File Name:   dist/win/services/Release/boxelyToolkit/ver2_5_5_1/content/dialog/dialogbase.js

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

 File Name:   dialogbase.js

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

function onConstructed()
{
    var dictionary = null;
    try
    {
        dictionary = scene.paramsDictionary;
    }
    catch(err)
    {
    }
    if (dictionary)
    {
        var keyList = dictionary.allKeys();
        var count   = keyList.count;
        for (var i = 0; i < count; ++i)
        {
            var key   = keyList.getValue(i);
            var value = dictionary.valueForKey(key);
            if (key == "dialogSize")
            {
                if (value == "small")
                {
                    scene.rootBox.styleId = "aolSmallDialog";
                }
                else if (value == "large")
                {
                    scene.rootBox.styleId = "aolLargeDialog";
                }
                else
                {
                    scene.rootBox.styleId = "aolMediumDialog";
                }
            }
            else
            {
                var box = scene.getBoxById(key);
                if (box)
                {
                    try
                    {
                        if (box == scene.rootBox)
                            box.title = value;
                        else
                            box.value = value;
                    }
                    catch(err)
                    {
                    }
                }
            }
        }
    }
}
